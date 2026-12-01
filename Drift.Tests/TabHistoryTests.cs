using System.Text.Json;

namespace Drift.Tests;

public class TabHistoryTests
{
    private static TabHistory Of(int current, params string[] urls) => new()
    {
        Pages = urls.Select(u => new PageVisit { Url = u, Title = "T " + u }).ToList(),
        Current = current,
    };

    private static string Reply(int current, params string[] urls) => JsonSerializer.Serialize(new
    {
        currentIndex = current,
        entries = urls.Select((u, i) => new { id = i + 10, url = u, title = "T " + u }).ToArray(),
    });

    [Fact]
    public void Reads_the_engines_list_and_where_the_page_is_in_it()
    {
        var history = TabHistory.Read(Reply(1, "https://a.com/", "https://b.com/", "https://c.com/"))!;
        Assert.Equal(["https://a.com/", "https://b.com/", "https://c.com/"], history.Pages.Select(p => p.Url));
        Assert.Equal("T https://b.com/", history.Pages[1].Title);
        Assert.Equal(1, history.Current);
    }

    [Fact]
    public void A_blank_page_before_the_first_isnt_history()
    {
        var history = TabHistory.Read(Reply(2, "about:blank", "https://a.com/", "https://b.com/"))!;
        Assert.Equal(["https://a.com/", "https://b.com/"], history.Pages.Select(p => p.Url));
        Assert.Equal(1, history.Current);
    }

    [Fact]
    public void Nothing_to_read_is_no_history()
    {
        Assert.Null(TabHistory.Read("not json"));
        Assert.Null(TabHistory.Read(Reply(0, "about:blank")));
    }

    [Fact]
    public void A_stand_in_page_reads_as_the_page_it_stands_for()
    {
        var real = new PageVisit { Url = "https://a.com/x?q=1&r=<2>", Title = "Ünïcode & \"quotes\" </script>" };
        var standIn = TabHistory.StandIn(real);
        Assert.StartsWith("data:text/html", standIn);
        var back = TabHistory.StandsFor(standIn)!;
        Assert.Equal(real.Url, back.Url);
        Assert.Equal(real.Title, back.Title);

        var history = TabHistory.Read(Reply(1, standIn, "https://b.com/"))!;
        Assert.Equal(["https://a.com/x?q=1&r=<2>", "https://b.com/"], history.Pages.Select(p => p.Url));
    }

    [Fact]
    public void An_ordinary_address_stands_for_nothing()
    {
        Assert.Null(TabHistory.StandsFor("https://a.com/"));
        Assert.Null(TabHistory.StandsFor("data:text/html,<p>hi</p>"));
        Assert.Null(TabHistory.StandsFor(null));
    }

    [Fact]
    public void Kept_on_disk_as_Firefox_does_ten_back_and_every_page_forward()
    {
        var urls = Enumerable.Range(0, 30).Select(i => $"https://a.com/{i}").ToArray();
        var trimmed = Of(20, urls).Trimmed(back: 10, forward: 50);
        Assert.Equal(20, trimmed.Pages.Count);
        Assert.Equal("https://a.com/10", trimmed.Pages[0].Url);
        Assert.Equal(10, trimmed.Current);
        Assert.Equal("https://a.com/20", trimmed.Pages[trimmed.Current].Url);
        Assert.Equal("https://a.com/29", trimmed.Pages[^1].Url);
    }

    [Fact]
    public void With_nothing_forward_it_rebuilds_the_way_back_then_loads_the_page()
    {
        var plan = Of(2, "https://a.com/", "https://b.com/", "https://c.com/").Rebuild();
        Assert.Equal(["https://a.com/", "https://b.com/"], plan.StandIns.Select(s => TabHistory.StandsFor(s)!.Url));
        Assert.Equal("https://c.com/", plan.ThenLoad);
        Assert.Equal(0, plan.StepsBack);
    }

    [Fact]
    public void With_pages_forward_every_page_is_a_stand_in_and_it_goes_back_to_the_one_it_was_on()
    {
        var plan = Of(1, "https://a.com/", "https://b.com/", "https://c.com/", "https://d.com/").Rebuild();
        Assert.Equal(["https://a.com/", "https://b.com/", "https://c.com/", "https://d.com/"],
            plan.StandIns.Select(s => TabHistory.StandsFor(s)!.Url));
        Assert.Null(plan.ThenLoad);
        Assert.Equal(2, plan.StepsBack);
    }

    [Fact]
    public void Its_page_is_the_one_it_was_on()
    {
        Assert.Equal("https://b.com/", Of(1, "https://a.com/", "https://b.com/").Page?.Url);
        Assert.Null(new TabHistory().Page);
    }

    [Fact]
    public void It_ends_on_its_page_however_the_address_is_written()
    {
        var history = Of(1, "https://a.com/", "https://b.com");
        Assert.True(history.EndsOn(new Uri("https://b.com/")));
        Assert.False(history.EndsOn(new Uri("https://a.com/")));
        Assert.False(new TabHistory().EndsOn(new Uri("https://a.com/")));
    }

    [Fact]
    public void Saved_and_read_back_with_the_session()
    {
        var tab = new SessionTab { Url = "https://b.com/", History = Of(1, "https://a.com/", "https://b.com/") };
        var back = JsonSerializer.Deserialize<SessionTab>(JsonSerializer.Serialize(tab))!;
        Assert.Equal(["https://a.com/", "https://b.com/"], back.History!.Pages.Select(p => p.Url));
        Assert.Equal(1, back.History.Current);
    }
}
