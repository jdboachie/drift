using Drift;
using Xunit;

public class SpringMotionAtTests
{
    [Fact]
    public void At_the_start_it_is_where_it_left_at_its_speed()
    {
        Assert.Equal((-40.0, 120.0), SpringMotion.At(offset: -40, velocity: 120, seconds: 0, duration: 0.3, bounce: 0.15));
    }

    [Fact]
    public void Without_a_bounce_it_is_the_Profile_strips_spring()
    {
        var (offset, velocity) = SpringMotion.At(-224, 300, 0.07, 0.18, bounce: 0);
        var (expected, expectedVelocity) = ProfileOrder.SpringAt(-224, 300, 0.07, 0.18);
        Assert.Equal(expected, offset, 6);
        Assert.Equal(expectedVelocity, velocity, 6);
    }

    [Theory]
    [InlineData(0.15, 0.05)]
    [InlineData(0.15, 0.12)]
    [InlineData(0.3, 0.2)]
    [InlineData(0.45, 0.4)]
    public void With_a_bounce_it_follows_the_springs_physics(double bounce, double seconds)
    {
        // The same spring, stepped through in tiny steps: x'' = -ω²x - 2ζωx'.
        const double duration = 0.3;
        var omega = 2 * System.Math.PI / duration;
        var zeta = 1 - bounce;
        double x = -60, v = 200, step = 1e-6;
        for (var t = 0.0; t < seconds - step / 2; t += step)
        {
            v += (-omega * omega * x - 2 * zeta * omega * v) * step;
            x += v * step;
        }
        var (offset, velocity) = SpringMotion.At(-60, 200, seconds, duration, bounce);
        Assert.Equal(x, offset, 2);
        Assert.Equal(v, velocity, 0);
    }

    [Fact]
    public void Given_time_it_comes_to_rest_at_its_end()
    {
        var (offset, velocity) = SpringMotion.At(-60, 200, 3, 0.3, 0.15);
        Assert.Equal(0, offset, 3);
        Assert.Equal(0, velocity, 3);
    }
}
