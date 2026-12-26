using System.Text;

namespace Veylo.Vault.Tests;

/// <summary>Upstream has no test of <c>SyncPayload.replacingCiphers</c>; these describe the port.</summary>
public sealed class SyncPayloadTests
{
    private const string Payload =
        """{"profile":{"id":"u","extra":1.50},"ciphers":[{"id":"a","name":"2.a"},{"id":"b","name":"2.b"}],"unknown":["é+"]}""";

    [Fact]
    public void One_item_is_replaced_in_place_and_the_rest_stays_as_sent() => Assert.Equal(
        """{"profile":{"id":"u","extra":1.50},"ciphers":[{"id":"a","name":"2.new","newField":true},{"id":"b","name":"2.b"}],"unknown":["é+"]}""",
        Replace(Payload, ("a", """{"id":"a","name":"2.new","newField":true}""")));

    [Fact]
    public void An_item_mapped_to_null_is_removed_and_a_new_one_is_added_in_id_order() => Assert.Equal(
        """{"profile":{"id":"u","extra":1.50},"ciphers":[{"id":"b","name":"2.b"},{"id":"c"},{"id":"d"}],"unknown":["é+"]}""",
        Replace(Payload, ("d", """{"id":"d"}"""), ("a", null), ("c", """{"id":"c"}""")));

    [Fact]
    public void Names_keep_the_casing_the_server_used() => Assert.Equal(
        """{"Ciphers":[{"Id":"a","Name":"2.new"}]}""",
        Replace("""{"Ciphers":[{"Id":"a","Name":"2.a"}]}""", ("a", """{"Id":"a","Name":"2.new"}""")));

    [Fact]
    public void A_payload_without_a_list_gets_one() => Assert.Equal(
        """{"profile":{},"ciphers":[{"id":"a"}]}""",
        Replace("""{"profile":{}}""", ("a", """{"id":"a"}""")));

    [Fact]
    public void An_element_that_is_no_object_is_kept() => Assert.Equal(
        """{"ciphers":[null,7,{"id":"b"}]}""",
        Replace("""{"ciphers":[null,7,{"id":"a"},{"id":"b"}]}""", ("a", null)));

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("""{"ciphers":[],"ciphers":[]}""")]
    public void A_payload_that_cannot_be_read_gives_null(string payload) => Assert.Null(Replace(payload, ("a", null)));

    private static string? Replace(string payload, params (string Id, string? Json)[] changes)
    {
        var map = changes.ToDictionary(
            change => change.Id,
            change => change.Json is null ? null : Encoding.UTF8.GetBytes(change.Json),
            StringComparer.Ordinal);
        return SyncPayload.ReplacingCiphers(Encoding.UTF8.GetBytes(payload), map) is { } result
            ? Encoding.UTF8.GetString(result)
            : null;
    }
}
