using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Routing;

/// <summary>
/// The area where routes can be planned. The initial focus is the municipality of Trento only; the
/// bounds enclose its walkable street network (with a small margin).
/// </summary>
public sealed class ServiceArea
{
    public static ServiceArea Trento { get; } = new(
        minLatitude: 45.97, minLongitude: 11.01,
        maxLatitude: 46.16, maxLongitude: 11.21);

    private ServiceArea(double minLatitude, double minLongitude, double maxLatitude, double maxLongitude)
    {
        MinLatitude = minLatitude;
        MinLongitude = minLongitude;
        MaxLatitude = maxLatitude;
        MaxLongitude = maxLongitude;
    }

    public double MinLatitude { get; }

    public double MinLongitude { get; }

    public double MaxLatitude { get; }

    public double MaxLongitude { get; }

    public bool Contains(GeoPoint point) =>
        point.Latitude >= MinLatitude && point.Latitude <= MaxLatitude &&
        point.Longitude >= MinLongitude && point.Longitude <= MaxLongitude;
}
