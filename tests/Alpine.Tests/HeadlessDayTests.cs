using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class HeadlessDayTests
{
    [TestMethod]
    public async Task ConformanceCommitsOneDepartureAndKeepsTheSameSeatsThroughTick20()
    {
        using var serial = await Run("--day", "conformance");
        using var reversed = await Run("--day", "conformance", "--workers", "2", "--reverse", "--irregular-frames");
        AssertSameOutcome(serial, reversed, 2, 1, 0);

        var input = serial.RootElement.GetProperty("outcome").GetProperty("input");
        var commands = input.GetProperty("commands").EnumerateArray().ToArray();
        CollectionAssert.AreEqual(new[] { 40L, 20L, 30L, 10L },
            commands.Where(command => command.GetProperty("kind").GetString() == "enqueue")
                .Select(command => command.GetProperty("id").GetInt64()).ToArray());
        Assert.IsTrue(JsonElement.DeepEquals(commands[^1], commands[^2]));
        Assert.AreEqual(10, commands[^1].GetProperty("tick").GetInt32());
        Assert.AreEqual(9, commands[^1].GetProperty("submitAfter").GetInt32());

        var departure = Events(serial, 10).Single();
        Assert.AreEqual(9001, departure.GetProperty("command").GetInt32());
        CollectionAssert.AreEqual(new[] { (10, 1, 1), (20, 2, 1), (30, 3, 1) }, Seats(departure));
        foreach (var tick in new[] { 11, 20 })
        {
            CollectionAssert.AreEqual(new[] { (10, 9001), (20, 9001), (30, 9001), (40, 0) },
                Tick(serial, tick).GetProperty("checkpoint").GetProperty("parties").EnumerateArray()
                    .Select(party => (party.GetProperty("id").GetInt32(), party.GetProperty("dispatch").GetInt32())).ToArray());
        }
        var totals = serial.RootElement.GetProperty("outcome").GetProperty("totals");
        Assert.AreEqual(1, totals.GetProperty("committedEvents").GetInt32());
        Assert.AreEqual(1, totals.GetProperty("duplicateCommands").GetInt32());
    }

    [TestMethod]
    public async Task FastDayMatchesHandCalculatedSeatsClosureAndJournalAcrossWorkers()
    {
        using var serial = await Run("--day", "fast");
        using var reversed = await Run("--day", "fast", "--workers", "3", "--reverse", "--irregular-frames");
        AssertSameOutcome(serial, reversed, 3, 2, 1, 0);

        var firstDeparture = Events(serial, 1)[0];
        CollectionAssert.AreEqual(new[] { (10, 1, 2), (20, 3, 1) }, Seats(firstDeparture));
        CollectionAssert.AreEqual(new[] { (10, 14, 14), (20, 7, 7) }, Journal(firstDeparture));

        var closure = Events(serial, 4);
        CollectionAssert.AreEqual(new[] { "closed", "blocked", "departed", "departed" },
            closure.Select(item => item.GetProperty("kind").GetString()).ToArray());
        var rerouted = closure[2];
        Assert.AreEqual(100042, rerouted.GetProperty("command").GetInt32());
        CollectionAssert.AreEqual(new[] { (30, 1, 1), (103, 2, 1), (101, 3, 1) }, Seats(rerouted));
        CollectionAssert.AreEqual(new[] { (30, 11, 11), (101, 11, 11), (103, 11, 11) }, Journal(rerouted));
        CollectionAssert.AreEqual(new[] { 12, 102 },
            rerouted.GetProperty("assignments")[0].GetProperty("route").EnumerateArray()
                .Select(edge => edge.GetInt32()).ToArray());

        var final = Tick(serial, 12).GetProperty("checkpoint").GetProperty("parties");
        foreach (var id in new[] { 40, 50, 60 })
            Assert.AreEqual(0, final.EnumerateArray().Single(party => party.GetProperty("id").GetInt32() == id)
                .GetProperty("dispatch").GetInt32());

        var totals = serial.RootElement.GetProperty("outcome").GetProperty("totals");
        Assert.AreEqual(30, totals.GetProperty("parties").GetInt32());
        Assert.AreEqual(18, totals.GetProperty("boardedPeople").GetInt32());
        Assert.AreEqual(186, totals.GetProperty("credits").GetInt32());
        Assert.AreEqual(186, totals.GetProperty("debits").GetInt32());
    }

    [TestMethod]
    public async Task ChangedWinnerWithIdenticalTotalsFailsAtTheFirstEvent()
    {
        using var serial = await Run("--day", "fast");
        var expected = JsonNode.Parse(serial.RootElement.GetRawText())!;
        expected["outcome"]!["trace"]![1]!["events"]![0]!["event"]!["assignments"]![1]!["party"] = 30;

        var directory = Directory.CreateTempSubdirectory("alpine-day-");
        try
        {
            var path = Path.Combine(directory.FullName, "expected.json");
            File.WriteAllText(path, expected.ToJsonString());
            var result = await HeadlessReplayTests.RunHeadless("--day", "fast", "--expect", path);
            Assert.AreEqual(4, result.ExitCode, result.Error);
            Assert.AreEqual("", result.Output);
            StringAssert.Contains(result.Error, "tick 1, resource station/1, event 100011 (sequence 1)");
            StringAssert.Contains(result.Error, "Expected party 30 at seat 3");
            StringAssert.Contains(result.Error, "actual party 20 at seat 3");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task<JsonDocument> Run(params string[] args)
    {
        var result = await HeadlessReplayTests.RunHeadless(args);
        Assert.AreEqual(0, result.ExitCode, result.Error);
        return JsonDocument.Parse(result.Output);
    }

    private static void AssertSameOutcome(JsonDocument serial, JsonDocument parallel, int workers, params int[] order)
    {
        Assert.AreEqual(1, parallel.RootElement.GetProperty("schema").GetInt32());
        Assert.IsTrue(JsonElement.DeepEquals(serial.RootElement.GetProperty("outcome"),
            parallel.RootElement.GetProperty("outcome")));

        var execution = parallel.RootElement.GetProperty("execution");
        Assert.AreEqual(workers, execution.GetProperty("observedThreads").GetInt32());
        Assert.AreEqual(workers, execution.GetProperty("peakConcurrentJobs").GetInt32());
        Assert.IsGreaterThan(0, execution.GetProperty("frameCount").GetInt32());
        CollectionAssert.AreEqual(order, execution.GetProperty("stagingOrder").EnumerateArray()
            .Select(key => key.GetInt32()).ToArray());
    }

    private static JsonElement Tick(JsonDocument report, int tick) =>
        report.RootElement.GetProperty("outcome").GetProperty("trace")[tick];

    private static JsonElement[] Events(JsonDocument report, int tick) =>
        Tick(report, tick).GetProperty("events").EnumerateArray().Select(entry => entry.GetProperty("event")).ToArray();

    private static (int, int, int)[] Seats(JsonElement item) => item.GetProperty("assignments").EnumerateArray()
        .Select(seat => (seat.GetProperty("party").GetInt32(), seat.GetProperty("firstSeat").GetInt32(),
            seat.GetProperty("seats").GetInt32())).ToArray();

    private static (int, int, int)[] Journal(JsonElement item) => item.GetProperty("journal").EnumerateArray()
        .Select(posting => (posting.GetProperty("party").GetInt32(), posting.GetProperty("debit").GetInt32(),
            posting.GetProperty("credit").GetInt32())).ToArray();
}
