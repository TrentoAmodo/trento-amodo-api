using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Application.Geocoding;

/// <summary>
/// Holds the <see cref="AddressIndex"/>, built once from the <see cref="IAddressCatalog"/> on first use
/// (the whole directory is a few thousand streets and tens of thousands of house numbers, a few MB in
/// memory). The dataset only changes on deploy, which restarts the application. A failed load is not
/// cached: the next search retries it.
/// </summary>
public sealed class AddressIndexProvider(IAddressCatalog catalog) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AddressIndex? _index;

    public async ValueTask<AddressIndex> GetAsync(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _index) is { } index)
            return index;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_index is null)
            {
                var loaded = await catalog.LoadAsync(cancellationToken);
                Volatile.Write(ref _index, new AddressIndex(loaded.Streets, loaded.HouseNumbers));
            }

            return _index!;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}
