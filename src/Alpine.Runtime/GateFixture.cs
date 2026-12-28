using System.Security.Cryptography;
using System.Text.Json;

namespace Alpine.Runtime;

public readonly record struct GateCommand(int Tick, int Id);

public sealed record GateResult(
    string FinalStateFingerprint,
    int CommittedEventCount,
    int DuplicateCount,
    int InitialTokenCount,
    int WaitingTokenCount,
    int AdmittedTokenCount,
    bool TokensConserved,
    bool FifoOrderPreserved);

public sealed class GateFixture
{
    private const int ReleaseSize = 2;
    private readonly GateCommand[] commands;
    private readonly int initialTokenCount;
    private readonly List<int> waiting;
    private readonly List<int> admitted = [];
    private readonly List<GateCommand> committed = [];
    private readonly HashSet<int> seen = [];
    private int nextCommand;
    private int duplicateCount;
    private long completedTicks;

    public GateFixture(int seed, IEnumerable<GateCommand> commands)
    {
        this.commands = commands.ToArray();
        var tickById = new Dictionary<int, int>();
        var lastTick = 0;
        foreach (var command in this.commands)
        {
            if (command.Tick <= 0 || command.Id <= 0 || command.Tick < lastTick)
                throw new ArgumentException("Commands need positive ticks and IDs, ordered by tick.");
            if (!tickById.TryAdd(command.Id, command.Tick) && tickById[command.Id] != command.Tick)
                throw new ArgumentException("A repeated command ID must have the same tick.");
            lastTick = command.Tick;
        }

        initialTokenCount = 4 + ((seed % 4) + 4) % 4;
        waiting = Enumerable.Range(1, initialTokenCount).ToList();
    }

    public void AdvanceTick(long tick)
    {
        if (tick != completedTicks + 1)
            throw new InvalidOperationException("The gate fixture requires consecutive ticks starting at 1.");

        while (nextCommand < commands.Length && commands[nextCommand].Tick == tick)
        {
            var command = commands[nextCommand++];
            if (!seen.Add(command.Id))
            {
                duplicateCount++;
                continue;
            }

            var released = Math.Min(ReleaseSize, waiting.Count);
            admitted.AddRange(waiting.GetRange(0, released));
            waiting.RemoveRange(0, released);
            committed.Add(command);
        }

        completedTicks = tick;
    }

    public GateResult GetResult()
    {
        var state = new
        {
            schema = 1,
            gateId = 1,
            releaseSize = ReleaseSize,
            waiting,
            admitted,
            committed = committed.Select(command => new { tick = command.Tick, id = command.Id })
        };
        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)));
        var allTokens = admitted.Concat(waiting).ToArray();
        var expectedTokens = Enumerable.Range(1, initialTokenCount);
        return new GateResult(
            fingerprint, committed.Count, duplicateCount, initialTokenCount, waiting.Count, admitted.Count,
            allTokens.Order().SequenceEqual(expectedTokens), allTokens.SequenceEqual(expectedTokens));
    }
}
