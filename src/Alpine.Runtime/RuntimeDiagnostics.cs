using System.Text.Json;
using System.Text.Json.Serialization;

namespace Alpine.Runtime;

public enum RuntimeHostKind { Headless, Desktop }
public enum DiagnosticSeverity { Information, Error }
public enum DiagnosticSubsystem { Lifecycle, Clock, Simulation }
public enum DiagnosticEvent
{
    Initializing, Running, Stopping, Disposed,
    ServiceInitializationFailed, ClockInitializationFailed, ClockSamplingFailed,
    TickFailed, ServiceDisposalFailed, ClockBacklogLimitReached
}

public sealed record RuntimeDiagnostic(
    DiagnosticSeverity Severity,
    DiagnosticSubsystem Subsystem,
    DiagnosticEvent Event,
    string Build,
    Guid OperationId,
    RuntimeHostKind Host,
    DateTimeOffset Utc,
    long? Tick,
    int? ServiceStage,
    string? Message)
{
    public string? SystemKey { get; init; }
    public WorldPhase? Phase { get; init; }
}

public interface IRuntimeDiagnosticSink
{
    void Write(RuntimeDiagnostic entry);
}

public sealed class JsonLinesDiagnosticSink(TextWriter writer) : IRuntimeDiagnosticSink
{
    private readonly TextWriter writer = writer ?? throw new ArgumentNullException(nameof(writer));
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public void Write(RuntimeDiagnostic entry) => writer.WriteLine(JsonSerializer.Serialize(entry, Options));
}

public sealed class RuntimeDiagnostics
{
    private readonly RuntimeHostKind host;
    private readonly int historyCapacity;
    private readonly IRuntimeDiagnosticSink? sink;
    private readonly Queue<RuntimeDiagnostic> history = new();

    public RuntimeDiagnostics(
        RuntimeHostKind host,
        int historyCapacity = 64,
        IRuntimeDiagnosticSink? sink = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(historyCapacity);
        this.host = host;
        this.historyCapacity = historyCapacity;
        this.sink = sink;
    }

    public Guid OperationId { get; } = Guid.NewGuid();
    public int SinkFailureCount { get; private set; }

    public IReadOnlyList<RuntimeDiagnostic> GetHistory() => history.ToArray();

    internal RuntimeDiagnostics Fork(bool publish) =>
        new(host, publish ? historyCapacity : 1, publish ? sink : null);

    internal void Record(
        DiagnosticEvent eventId,
        DiagnosticSubsystem subsystem = DiagnosticSubsystem.Lifecycle,
        int? serviceStage = null,
        long? tick = null,
        SystemExecutionException? systemFailure = null)
    {
        // Log fixed messages and registered system keys. Exceptions can contain private data.
        var message = eventId switch
        {
            DiagnosticEvent.ServiceInitializationFailed =>
                "Check the registered service at this startup stage and verify its prerequisites.",
            DiagnosticEvent.ClockInitializationFailed =>
                "Check the monotonic time provider before starting the host.",
            DiagnosticEvent.ClockSamplingFailed =>
                "Check the monotonic time provider and rebase after a declared interruption.",
            DiagnosticEvent.ClockBacklogLimitReached =>
                "The fixed-step backlog reached its stop threshold. Inspect the tick workload and frame budget.",
            DiagnosticEvent.TickFailed =>
                "Inspect the simulation callback for the reported tick.",
            DiagnosticEvent.ServiceDisposalFailed =>
                "Inspect resource cleanup for the registered service at this stage.",
            _ => null
        };
        var entry = new RuntimeDiagnostic(
            message is null ? DiagnosticSeverity.Information : DiagnosticSeverity.Error,
            subsystem, eventId, RuntimeInfo.InformationalVersion, OperationId, host,
            DateTimeOffset.UtcNow, tick, serviceStage, message)
        {
            SystemKey = systemFailure?.SystemKey,
            Phase = systemFailure?.Phase
        };

        if (history.Count == historyCapacity)
            history.Dequeue();

        history.Enqueue(entry);
        try
        {
            sink?.Write(entry);
        }
        catch (Exception)
        {
            // Keep the in-memory history and let startup or shutdown continue.
            SinkFailureCount++;
        }
    }
}
