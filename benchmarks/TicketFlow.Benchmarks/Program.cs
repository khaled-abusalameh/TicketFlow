using System.Text.Json;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using StackExchange.Redis;
using TicketFlow.Application.Catalog;

BenchmarkRunner.Run<CacheDecode>();

[MemoryDiagnoser]
[JsonExporterAttribute.Full]
[SimpleJob(launchCount: 1, warmupCount: 3, iterationCount: 10)]
public class CacheDecode
{
    [Params(500, 5000)]
    public int Seats { get; set; }
    private RedisValue payload;

    [GlobalSetup]
    public void Setup()
    {
        var map = new SeatMap(Guid.Parse("d15bd3e0-c29e-44af-a772-51470ebad9fe"),
            Enumerable.Range(0, Seats).Select(i => new SeatView(Guid.NewGuid(), $"A{i:0000}", "Stalls", 35m, "JOD",
                i % 3 == 0 ? "Held" : "Available", i % 3 == 0 ? DateTimeOffset.UnixEpoch.AddYears(60) : null, "0000000000000123")).ToArray());
        payload = JsonSerializer.SerializeToUtf8Bytes(new Envelope<SeatMap>(map));
        if (JsonSerializer.Serialize(Utf16String()) != JsonSerializer.Serialize(Utf8Bytes()))
            throw new InvalidOperationException("Candidates differ semantically");
    }

    // Former cache-hit expression: Redis bytes -> UTF-16 string -> JSON parser.
    [Benchmark(Baseline = true)]
    public SeatMap? Utf16String() => JsonSerializer.Deserialize<Envelope<SeatMap>>(payload.ToString())!.Value;

    [Benchmark]
    public SeatMap? Utf8Bytes() => JsonSerializer.Deserialize<Envelope<SeatMap>>((byte[])payload!)!.Value;

    private sealed record Envelope<T>(T? Value);
}
