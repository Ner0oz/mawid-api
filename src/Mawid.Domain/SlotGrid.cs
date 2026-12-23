namespace Mawid.Domain;

/// <summary>Visits start every 15 minutes, and services and shifts are multiples of it.</summary>
public static class SlotGrid
{
    public const int Minutes = 15;

    public static bool Contains(TimeOnly time) => time.Ticks % TimeSpan.FromMinutes(Minutes).Ticks == 0;
}
