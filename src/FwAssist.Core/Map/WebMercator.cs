namespace FwAssist.Core.Map;

/// <summary>
/// The slippy-map tile math every OSM tile uses: a position becomes a pixel in the whole world map
/// at a zoom, and back. Pure functions, so the map control and the tests
/// share one implementation.
/// </summary>
public static class WebMercator
{
    public const int TileSizePixels = 256;

    /// <summary>Web Mercator stops here; past it the projection runs off to infinity.</summary>
    public const double MaxLatitude = 85.05112878;

    // The WGS84 equator, which Web Mercator's world map spans from edge to edge.
    private const double EquatorMetres = 40_075_016.686;

    /// <summary>
    /// The tile level a map at <paramref name="zoom"/> is drawn from. A zoom need not be whole: between
    /// two levels the map shows the nearer one's tiles, a little larger or smaller.
    /// </summary>
    public static int LevelOf(double zoom) => (int)Math.Round(zoom, MidpointRounding.AwayFromZero);

    /// <summary>The pixel of <paramref name="point"/> in the whole world map at <paramref name="zoom"/>.</summary>
    public static (double X, double Y) ToWorldPixel(GeoPoint point, double zoom)
    {
        ArgumentNullException.ThrowIfNull(point);
        var size = WorldSize(zoom);
        var latitude = Math.Clamp(point.Latitude, -MaxLatitude, MaxLatitude);
        var sinLat = Math.Sin(latitude * Math.PI / 180.0);
        var x = size * ((point.Longitude / 360.0) + 0.5);
        var y = size * (0.5 - (Math.Log((1 + sinLat) / (1 - sinLat)) / (4 * Math.PI)));
        return (x, y);
    }

    /// <summary>
    /// The inverse of <see cref="ToWorldPixel"/>. A pixel off the world's edge -- a map dragged
    /// past the pole or the date line -- is clamped onto it, never handed back as a position
    /// <see cref="GeoPoint"/> would refuse.
    /// </summary>
    public static GeoPoint ToGeo(double worldX, double worldY, double zoom)
    {
        var size = WorldSize(zoom);
        var x = Math.Clamp(worldX, 0, size);
        var y = Math.Clamp(worldY, 0, size);
        var longitude = ((x / size) - 0.5) * 360.0;
        var latitude = ((2 * Math.Atan(Math.Exp(Math.PI * (1 - (2 * y / size))))) - (Math.PI / 2)) * 180.0 / Math.PI;
        return new GeoPoint(Math.Clamp(latitude, -MaxLatitude, MaxLatitude), Math.Clamp(longitude, -180, 180));
    }

    public static (int X, int Y) ToTileIndex(double worldX, double worldY) =>
        ((int)Math.Floor(worldX / TileSizePixels), (int)Math.Floor(worldY / TileSizePixels));

    /// <summary>The middle of an inclusive tile range, as a tile source reports its bounds.</summary>
    public static GeoPoint CenterOfTiles(int zoom, int minX, int maxX, int minY, int maxY) =>
        ToGeo((minX + maxX + 1.0) * TileSizePixels / 2.0, (minY + maxY + 1.0) * TileSizePixels / 2.0, zoom);

    /// <summary>
    /// How many metres on the ground one map pixel spans at <paramref name="latitude"/> and
    /// <paramref name="zoom"/>: the equator's length over the world map's width, shrunk by the
    /// cosine of the latitude as Mercator stretches the map towards the poles.
    /// </summary>
    public static double MetresPerPixel(double latitude, double zoom)
    {
        var clamped = Math.Clamp(latitude, -MaxLatitude, MaxLatitude);
        return EquatorMetres * Math.Cos(clamped * Math.PI / 180.0) / WorldSize(zoom);
    }

    private static double WorldSize(double zoom) => TileSizePixels * Math.Pow(2, zoom);
}
