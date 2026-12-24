using Avalonia.Input.GestureRecognizers;

namespace FwAssist.Ui.Controls;

/// <summary>
/// The arithmetic of <see cref="EdgeBounce"/>: how far a list follows a finger that pulls it past
/// its end, and how it comes back once let go. Distances are in dp along one axis, signed.
/// </summary>
public static class RubberBand
{
    /// <summary>How much of the first dp of a pull the list follows.</summary>
    public const double Give = 0.55;

    /// <summary>The spring's angular frequency, per second: back to rest in about half a second.</summary>
    public const double Stiffness = 12.0;

    /// <summary>The fastest a fling may throw the list past its end, in dp per second.</summary>
    public const double MaxFling = 2500.0;

    /// <summary>
    /// How far the list has moved once the finger has pulled <paramref name="pull"/> past its end.
    /// It follows less the further it is pulled and never moves by more than
    /// <paramref name="viewport"/>.
    /// </summary>
    public static double Stretch(double pull, double viewport)
    {
        if (viewport <= 0)
        {
            return 0;
        }

        var distance = Math.Abs(pull);
        return Math.Sign(pull) * (1 - (1 / ((distance * Give / viewport) + 1))) * viewport;
    }

    /// <summary>The pull that moves the list by <paramref name="shown"/>: <see cref="Stretch"/> backwards.</summary>
    public static double Pull(double shown, double viewport)
    {
        if (viewport <= 0)
        {
            return 0;
        }

        // Stretch never reaches the viewport, so neither does what is caught here.
        var distance = Math.Min(Math.Abs(shown), viewport * 0.99);
        return Math.Sign(shown) * distance * viewport / (Give * (viewport - distance));
    }

    /// <summary>
    /// Where a list that stood at <paramref name="shown"/>, moving at <paramref name="velocity"/> dp
    /// per second, is after <paramref name="elapsed"/>: a critically damped spring, solved for the
    /// time that has passed, not stepped per frame, so a frame that comes late lands in the right place.
    /// </summary>
    public static (double Shown, double Velocity) Settle(double shown, double velocity, TimeSpan elapsed)
    {
        var t = Math.Max(0, elapsed.TotalSeconds);
        var decay = Math.Exp(-Stiffness * t);
        var drive = velocity + (Stiffness * shown);
        return ((shown + (drive * t)) * decay, (velocity - (Stiffness * drive * t)) * decay);
    }

    /// <summary>
    /// How far a list let go at <paramref name="velocity"/> dp per second runs on in
    /// <paramref name="elapsed"/>, and how fast it still is then. It slows the way Avalonia's own
    /// scroll gesture does, so a swipe this class has to finish runs out like any other.
    /// </summary>
    public static (double Distance, double Velocity) Coast(double velocity, TimeSpan elapsed)
    {
        var t = Math.Max(0, elapsed.TotalSeconds);
        var left = Math.Pow(ScrollGestureRecognizer.InertialResistance, t);
        return (velocity * (left - 1) / Math.Log(ScrollGestureRecognizer.InertialResistance), velocity * left);
    }

    /// <summary>Whether a list running on has become too slow to see.</summary>
    public static bool HasRunOut(double velocity) => Math.Abs(velocity) < 5;

    /// <summary>Whether the spring has come close enough to rest to stop drawing it.</summary>
    public static bool IsAtRest(double shown, double velocity) => Math.Abs(shown) < 0.5 && Math.Abs(velocity) < 10;
}
