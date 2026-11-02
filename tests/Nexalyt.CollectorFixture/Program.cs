using System.Buffers.Binary;
using System.Text;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests.CollectorFixture;

// Test executable ONLY. No Windows reader, native imports, hardware, file writes, network or descendants.
internal static class Program
{
    public static async Task<int> Main()
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        var session = Guid.NewGuid();
        long sequence = 0;
        try
        {
            while (true)
            {
                var request = await CollectorProtocol.ReadRequestAsync(input, CancellationToken.None);
                var mode = request.ProviderId["fixture/".Length..];
                if (mode == "hang") { await Task.Delay(Timeout.Infinite); }
                if (mode == "crash") { return 17; }
                if (mode == "stderr") { await Console.Error.WriteAsync(new string('x', 256 * 1024)); await Console.Error.FlushAsync(); }
                if (mode is "oversize" or "negative" or "truncated" or "json")
                {
                    var header = new byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(header, mode switch
                    {
                        "oversize" => CollectorProtocol.MaximumMessageBytes + 1,
                        "negative" => -1,
                        "truncated" => 10,
                        _ => 1,
                    });
                    await output.WriteAsync(header);
                    if (mode is "truncated" or "json") { await output.WriteAsync(Encoding.UTF8.GetBytes("{")); }
                    await output.FlushAsync();
                    if (mode == "oversize") { await Task.Delay(Timeout.Infinite); }
                    return 0;
                }

                var capability = new MetricCapability("fixture.value", "%", "supplied-only", "test-only");
                var current = mode == "replay" ? 0 : sequence++;
                var measurement = new Measurement(capability.MetricId, mode == "missing" ? null : 0, "%", DateTimeOffset.UtcNow,
                    request.ProviderId, mode == "missing" ? MeasurementQuality.Unavailable : MeasurementQuality.Synthetic,
                    mode == "missing" ? "FixtureMissing" : "FixtureOnly");
                var observation = new MetricObservation(session, "fixture", "1", capability, current, current, current,
                    1000, null, 0, measurement);
                var reply = new CollectorProtocol.Reply(CollectorProtocol.Version,
                    mode == "correlation" ? Guid.NewGuid() : request.RequestId, [observation]);
                await CollectorProtocol.WriteReplyAsync(output, reply, CancellationToken.None);
                if (mode == "late") { await Task.Delay(Timeout.Infinite); }
            }
        }
        catch (EndOfStreamException) { return 0; }
    }
}
