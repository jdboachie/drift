using System;
using System.Linq;
using Drift;
using Xunit;

public class HistoryBookTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Each_Profile_keeps_its_own_pages()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://a.example/", "A", Now);
        book.Record("Profile 2", "https://b.example/", "B", Now);
        Assert.Equal(["https://a.example/"], book.In("Default").Select(e => e.Url));
        Assert.Equal(["https://b.example/"], book.In("Profile 2").Select(e => e.Url));
    }

    [Fact]
    public void The_same_page_in_two_Profiles_is_two_entries()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://a.example/", "A", Now);
        book.Record("Profile 2", "https://a.example/", "A", Now.AddMinutes(1));
        Assert.Equal(1, book.In("Default").Single().Visits);
        Assert.Equal(1, book.In("Profile 2").Single().Visits);
    }

    [Fact]
    public void Clearing_one_Profile_leaves_the_others()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://a.example/", "A", Now);
        book.Record("Profile 2", "https://b.example/", "B", Now);
        book.Clear("Profile 2", since: null);
        Assert.Empty(book.In("Profile 2"));
        Assert.Single(book.In("Default"));
    }

    [Fact]
    public void Clearing_from_a_time_keeps_what_came_before()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://old.example/", "Old", Now.AddDays(-3));
        book.Record("Default", "https://new.example/", "New", Now);
        book.Clear("Default", since: Now.AddHours(-1));
        Assert.Equal(["https://old.example/"], book.In("Default").Select(e => e.Url));
    }

    [Fact]
    public void Removing_a_page_removes_it_from_that_Profile_only()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://a.example/", "A", Now);
        book.Record("Profile 2", "https://a.example/", "A", Now);
        Assert.True(book.Remove("Default", "https://a.example/"));
        Assert.Empty(book.In("Default"));
        Assert.Single(book.In("Profile 2"));
    }

    [Fact]
    public void History_from_before_Profiles_is_the_default_Profiles()
    {
        var book = new HistoryBook();
        book.Load([new HistoryEntry { Url = "https://a.example/", Title = "A", Visits = 3, LastVisit = Now }]);
        Assert.Single(book.In(ProfileIds.Default));
        Assert.Equal(ProfileIds.Default, book.Everything.Single().Profile);
    }

    [Fact]
    public void A_deleted_Profiles_history_goes_with_it()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://a.example/", "A", Now);
        book.Record("Profile 2", "https://b.example/", "B", Now);
        book.Forget("Profile 2");
        Assert.Empty(book.In("Profile 2"));
        Assert.Single(book.Everything);
    }

    [Fact]
    public void A_title_is_set_in_its_own_Profile()
    {
        var book = new HistoryBook();
        book.Record("Default", "https://a.example/", "A", Now);
        book.Record("Profile 2", "https://a.example/", "A", Now);
        Assert.True(book.SetTitle("Profile 2", "https://a.example/", "Renamed"));
        Assert.Equal("A", book.In("Default").Single().Title);
        Assert.Equal("Renamed", book.In("Profile 2").Single().Title);
    }

    [Fact]
    public void Each_Profile_keeps_at_most_its_own_share()
    {
        var book = new HistoryBook();
        for (var i = 0; i <= HistoryBook.MostEach; i++) book.Record("Profile 2", $"https://p{i}.example/", "", Now.AddSeconds(i));
        book.Record("Default", "https://a.example/", "A", Now);
        Assert.Equal(HistoryBook.MostEach, book.In("Profile 2").Count());
        Assert.Single(book.In("Default"));
    }
}
