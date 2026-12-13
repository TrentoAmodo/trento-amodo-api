using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Application.Geocoding;

/// <summary>The official street directory and house numbers.</summary>
public sealed record AddressCatalog(IReadOnlyList<Street> Streets, IReadOnlyList<HouseNumber> HouseNumbers);

/// <summary>Outbound port to the store of official addresses.</summary>
public interface IAddressCatalog
{
    /// <summary>Loads every street and house number of the service area.</summary>
    Task<AddressCatalog> LoadAsync(CancellationToken cancellationToken);
}
