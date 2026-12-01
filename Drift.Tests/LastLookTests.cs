using Drift;
using Xunit;

public class LastLookTests
{
    [Fact]
    public void Its_last_look_is_for_the_page_it_was_taken_on()
    {
        var look = new LastLook([7], "https://b.example/");
        Assert.Equal(new byte[] { 7 }, look.At("https://b.example/"));
    }

    [Fact]
    public void Its_last_look_is_only_for_the_page_it_was_taken_on()
    {
        var look = new LastLook([7], "https://b.example/deep");
        Assert.Null(look.At("https://b.example/"));
        Assert.Null(look.At(null));
    }
}
