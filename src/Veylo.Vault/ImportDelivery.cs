namespace Veylo.Vault;

/// <summary>
/// An import that stopped part way: how many items the server confirmed, how many may or may not have arrived, and how
/// many were not sent.
/// </summary>
public sealed class ImportDeliveryException(int confirmed, int uncertain, int notSent, Exception cause)
    : Exception($"Import stopped: {confirmed} confirmed, {uncertain} unconfirmed, {notSent} not sent", cause)
{
    public int Confirmed { get; } = confirmed;

    public int Uncertain { get; } = uncertain;

    public int NotSent { get; } = notSent;
}

public static class ImportDelivery
{
    /// <summary>
    /// Sends each batch once, in order. A batch that failed or lost its reply is never sent again: the server may have
    /// accepted it. The bodies are made before this is called, so that an item that cannot be encrypted leaves nothing
    /// half imported.
    /// </summary>
    /// <exception cref="ImportDeliveryException">A batch was not confirmed; nothing after it was sent.</exception>
    public static async Task SendAsync(IReadOnlyList<(byte[] Body, int Count)> batches, Func<byte[], Task> deliver)
    {
        var confirmed = 0;
        var total = batches.Sum(batch => batch.Count);
        foreach (var (body, count) in batches)
        {
            try
            {
                await deliver(body);
            }
            catch (Exception error) when (error is ApiException or OperationCanceledException or HttpRequestException
                or IOException or ObjectDisposedException)
            {
                throw new ImportDeliveryException(confirmed, count, total - confirmed - count, error);
            }

            confirmed += count;
        }
    }
}
