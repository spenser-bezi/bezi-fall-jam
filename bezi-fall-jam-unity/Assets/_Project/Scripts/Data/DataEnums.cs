namespace FallIsLife.Data
{
    /// <summary>Leg weather shown on route cards (GDD §7).</summary>
    public enum WeatherType
    {
        Clear,
        Breezy,
        Foggy,
        Stormy
    }

    /// <summary>Pickup kinds from GDD §5.7.</summary>
    public enum PickupType
    {
        Food,
        LostGoose,
        Thermal
    }
}
