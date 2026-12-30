namespace XivBackup.App;

internal sealed class HistoryOperationSlot : IDisposable
{
    int epoch;
    CancellationTokenSource? current;

    public bool IsActive => current is not null;

    public (int Epoch, CancellationTokenSource Source) Begin()
    {
        Cancel();
        var source = new CancellationTokenSource();
        current = source;
        return (++epoch, source);
    }

    public bool IsCurrent(int value) => value == epoch && current is not null;

    public void Complete(int value)
    {
        if (value == epoch) current = null;
    }

    public void Cancel()
    {
        if (current is null)
        {
            epoch++;
            return;
        }
        epoch++;
        var source = current;
        current = null;
        source.Cancel();
    }

    public void Dispose() => Cancel();
}
