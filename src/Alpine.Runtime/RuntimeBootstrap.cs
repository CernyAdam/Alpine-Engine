namespace Alpine.Runtime;

public static class RuntimeBootstrap
{
    public static int Run(RuntimeHostKind kind, TextWriter diagnosticOutput)
    {
        var diagnostics = new RuntimeDiagnostics(kind, sink: new JsonLinesDiagnosticSink(diagnosticOutput));
        using var host = new RuntimeHost(diagnostics, new FixedStepClock(ticksPerSecond: 60, maxTicksPerFrame: 8));
        host.Start();
        host.Stop();
        return host.ExitCode;
    }
}
