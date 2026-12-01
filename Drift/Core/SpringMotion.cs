using System;

namespace Drift;

/// <summary>
/// A spring stepped frame by frame, for what the compositor can't animate (a layout width).
/// Tuned like Spring (and Apple): a perceptual duration and a bounce. No UI here, so it can be tested.
/// </summary>
public sealed class SpringMotion
{
    private readonly double _omega;
    private readonly double _damping;

    public SpringMotion(double duration, double bounce)
    {
        _omega = 2 * Math.PI / duration;
        _damping = 1 - bounce;
    }

    public double Position { get; set; }
    public double Target { get; set; }

    /// <summary>Units per second.</summary>
    public double Velocity { get; set; }

    /// <summary>Less than half a unit from its target, and all but still.</summary>
    public bool AtRest => Math.Abs(Position - Target) < 0.5 && Math.Abs(Velocity) < 10;

    /// <summary>
    /// Where a spring of this duration and bounce has got to, <paramref name="seconds"/> after it left
    /// <paramref name="offset"/> from its end at <paramref name="velocity"/>, and how fast it's going then: worked out
    /// rather than stepped, for a spring the compositor is running, which the window can't ask (Spring.To).
    /// </summary>
    public static (double Offset, double Velocity) At(double offset, double velocity, double seconds, double duration, double bounce)
    {
        if (seconds <= 0) return (offset, velocity);
        var omega = 2 * Math.PI / duration;
        var zeta = 1 - bounce;
        if (zeta >= 1)
        {
            var b = velocity + omega * offset;
            var fade = Math.Exp(-omega * seconds);
            return ((offset + b * seconds) * fade, (velocity - omega * b * seconds) * fade);
        }
        // Underdamped: x = e^(−ζωt)(A cos ω't + B sin ω't), with ω' = ω√(1 − ζ²).
        var decay = zeta * omega;
        var swing = omega * Math.Sqrt(1 - zeta * zeta);
        var a = offset;
        var sine = (velocity + decay * a) / swing;
        var damp = Math.Exp(-decay * seconds);
        var (cos, sin) = (Math.Cos(swing * seconds), Math.Sin(swing * seconds));
        return (damp * (a * cos + sine * sin),
            damp * ((sine * swing - decay * a) * cos - (a * swing + decay * sine) * sin));
    }

    /// <summary>Moves it on by some time, in millisecond steps (a frame at a time is too coarse to be stable).</summary>
    public void Step(double seconds)
    {
        for (var left = seconds; left > 0; left -= 0.001)
        {
            var dt = Math.Min(0.001, left);
            var acceleration = -_omega * _omega * (Position - Target) - 2 * _damping * _omega * Velocity;
            Velocity += acceleration * dt;
            Position += Velocity * dt;
        }
    }
}
