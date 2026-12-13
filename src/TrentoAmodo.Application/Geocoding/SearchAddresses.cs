using TrentoAmodo.Domain.Geocoding;

namespace TrentoAmodo.Application.Geocoding;

/// <summary>Request to find the addresses a free-text query refers to.</summary>
/// <param name="Text">What the user typed.</param>
/// <param name="Limit">Maximum number of candidates (1 to <see cref="AddressIndex.MaxLimit"/>).</param>
public sealed record SearchAddressesQuery(string Text, int Limit = AddressIndex.DefaultLimit);

/// <summary>Use case: forward geocoding of a free-text address within the service area.</summary>
public sealed class SearchAddressesHandler(AddressIndexProvider indexProvider)
{
    public async Task<IReadOnlyList<AddressMatch>> HandleAsync(
        SearchAddressesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var index = await indexProvider.GetAsync(cancellationToken);
        return index.Search(query.Text, query.Limit);
    }
}
