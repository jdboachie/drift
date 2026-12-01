using Drift;
using Xunit;

public class EmptyPageTests
{
    private static readonly string[] NewTab = ["Ctrl", "T"];
    private static readonly string[] Reopen = ["Ctrl", "Shift", "T"];

    [Fact]
    public void Opening_a_tab_is_always_there_with_its_keys()
    {
        var rows = EmptyPage.Rows(NewTab, Reopen, anyClosed: false);
        var row = Assert.Single(rows);
        Assert.Equal("Open a tab", row.Label);
        Assert.Equal(NewTab, row.Keys);
    }

    [Fact]
    public void Reopening_shows_only_when_a_tab_was_closed()
    {
        // Static text for something that would do nothing is noise, and greying it out would fail the contrast rule.
        var rows = EmptyPage.Rows(NewTab, Reopen, anyClosed: true);
        Assert.Equal(["Open a tab", "Reopen closed tab"], rows.Select(r => r.Label));
        Assert.Equal(Reopen, rows[1].Keys);
    }

    [Fact]
    public void The_keys_are_the_ones_set_in_Settings()
    {
        var rows = EmptyPage.Rows(["Alt", "N"], ["Alt", "Shift", "N"], anyClosed: true);
        Assert.Equal(["Alt", "N"], rows[0].Keys);
        Assert.Equal(["Alt", "Shift", "N"], rows[1].Keys);
    }
}
