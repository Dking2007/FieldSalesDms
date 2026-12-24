using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests.M4;

public class GeoFixtureTests
{
    [Fact]
    public void Haversine_one_thousandth_degree_latitude_is_111_meters() =>
        Assert.InRange(Geo.DistanceMeters(21, 105, 21.001, 105), 111.1, 111.3);

    [Fact]
    public void Haversine_250_and_150_meter_fixtures()
    {
        Assert.Equal(250.19, Geo.DistanceMeters(21, 105, 21.00225, 105), 0.1);
        Assert.Equal(150.11, Geo.DistanceMeters(21, 105, 21.00135, 105), 0.1);
    }

    [Fact]
    public void Box_contains_point_at_radius()
    {
        var (minLat, maxLat, minLng, maxLng) = Geo.Box(21, 105, 1000);
        // 999 m theo bốn hướng (tránh so bằng ở đúng mép)
        var dLat = 999 / 111_195.0;
        var dLng = 999 / (111_195.0 * Math.Cos(21 * Math.PI / 180));
        foreach (var (lat, lng) in new[] { (21 + dLat, 105.0), (21 - dLat, 105.0), (21.0, 105 + dLng), (21.0, 105 - dLng) })
        {
            Assert.InRange(Geo.DistanceMeters(21, 105, lat, lng), 990, 1000);
            Assert.InRange(lat, minLat, maxLat);
            Assert.InRange(lng, minLng, maxLng);
        }
    }
}
