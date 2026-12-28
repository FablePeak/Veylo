using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Veylo.Crypto;
using Veylo.Vault;

// Sustained full decodes of a synthetic vault. Keep one vault alive until its replacement is ready.
const int Items = 250;
const int Iterations = 1800;
var now = DateTimeOffset.UnixEpoch;
using var key = SymmetricKeyPair.FromCombined(RandomNumberGenerator.GetBytes(64));
var ciphers = new JsonArray();
for (var i = 0; i < Items; i++)
{
    var item = JsonNode.Parse(CipherEditor.NewCipher(CipherKind.Login, new CipherEdit
    {
        Name = $"Example {i}", Username = "demo", Password = $"test-{i}", Uris = ["https://example.org/"],
    }, key, now))!.AsObject();
    item["id"] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
    item["revisionDate"] = "1970-01-01T00:00:00Z";
    ciphers.Add((JsonNode)item);
}
var payload = System.Text.Encoding.UTF8.GetBytes(
    "{\"profile\":{\"id\":\"demo\",\"email\":\"demo@example.org\",\"key\":\"2.a|b|c\"},\"ciphers\":" + ciphers.ToJsonString() + "}");
var current = VaultDecoder.Decode(payload, key);
void Refresh()
{
    var next = VaultDecoder.Decode(payload, key);
    if (next.Items.Count != Items || next.Items[0].Password != "test-0") throw new InvalidDataException();
    current.Dispose();
    current = next;
}

for (var i = 0; i < 50; i++) Refresh();
List<double> pauses = [with(capacity: Iterations * 2)];
var initial = GC.CollectionCount(0);
var gen1 = GC.CollectionCount(1);
var gen2 = GC.CollectionCount(2);
var last = initial;
var lastIndex = GC.GetGCMemoryInfo().Index;
var watch = Stopwatch.StartNew();
// Of every thread: a large vault is decrypted on several.
var start = GC.GetTotalAllocatedBytes(precise: true);
for (var i = 0; i < Iterations; i++)
{
    Refresh();
    if (GC.CollectionCount(0) == last) continue;
    last = GC.CollectionCount(0);
    var info = GC.GetGCMemoryInfo();
    if (info.Index == lastIndex) continue;
    lastIndex = info.Index;
    foreach (var duration in info.PauseDurations)
        if (duration > TimeSpan.Zero) pauses.Add(duration.TotalMilliseconds);
}
var allocated = GC.GetTotalAllocatedBytes(precise: true) - start;
watch.Stop();
current.Dispose();
pauses.Sort();
Console.WriteLine($"{Iterations} x {Items} logins, {allocated / Iterations:N0} bytes/decode, {watch.Elapsed.TotalSeconds:F2} s");
Console.WriteLine($"GC counts {last - initial}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}");
Console.WriteLine($"Sampled {pauses.Count} pauses (last completed GC per decode), total {pauses.Sum():F2} ms");
if (pauses.Count >= 100)
    Console.WriteLine($"p99 {pauses[(int)Math.Ceiling(pauses.Count * 0.99) - 1]:F3} ms");
