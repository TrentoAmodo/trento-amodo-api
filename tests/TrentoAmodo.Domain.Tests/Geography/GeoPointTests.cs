using TrentoAmodo.Domain.Geography;

namespace TrentoAmodo.Domain.Tests.Geography;

public class GeoPointTests
{
    [Fact]
    public void DistanceMetersTo_is_zero_for_the_same_point()
    {
        var point = new GeoPoint(46.0670, 11.1211);

        Assert.Equal(0, point.DistanceMetersTo(point), precision: 6);
    }

    [Fact]
    public void DistanceMetersTo_matches_a_known_distance()
    {
        // Piazza Duomo -> Trento railway station: about 560 m.
        var duomo = new GeoPoint(46.06737, 11.12106);
        var station = new GeoPoint(46.07222, 11.11900);

        Assert.InRange(duomo.DistanceMetersTo(station), 550, 570);
        Assert.Equal(duomo.DistanceMetersTo(station), station.DistanceMetersTo(duomo), precision: 6);
    }
}
