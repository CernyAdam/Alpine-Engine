using System.Numerics;
using System.Text.Json;
using Alpine.CarrierSample;
using Alpine.Runtime;

namespace Alpine.Headless;

internal static class CarriersCli
{
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args is not ["--carriers"] and not ["--carriers", "--checkpoint", _])
        {
            error.WriteLine("Usage: Alpine.Headless --carriers [--checkpoint <file>]");
            return 1;
        }

        try
        {
            var checkpoint = args.Length == 3 ? args[2] : null;
            var run = new CarrierRun(RuntimeHostKind.Headless, irregularFrames: checkpoint is not null);
            using (run)
                foreach (var marker in CarrierReference.Markers)
                    run.Reach(marker, Matrix4x4.CreateTranslation(CarrierReference.RestBody),
                        Matrix4x4.CreateTranslation(CarrierReference.RestGrip - CarrierReference.RestBody), checkpoint);
            output.WriteLine(JsonSerializer.Serialize(run.Evidence(), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            return 0;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
    }
}
