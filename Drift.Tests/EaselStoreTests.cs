using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Drift;
using Xunit;

public class EaselStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "drift-easels-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void An_Easel_s_address_carries_its_id_and_back()
    {
        var id = EaselStore.NewId();
        var uri = EaselStore.UriFor(id);
        Assert.Equal("https://easel.drift.example/app/index.html#" + id, uri.AbsoluteUri);
        Assert.Equal(id, EaselStore.IdOf(uri.AbsoluteUri));
        Assert.True(EaselStore.IsEaselPage(uri.AbsoluteUri));
    }

    [Fact]
    public void Other_addresses_are_no_Easel()
    {
        Assert.Null(EaselStore.IdOf("https://example.com/app/index.html#abc"));
        Assert.Null(EaselStore.IdOf("https://easel.drift.example/app/index.html#../x"));
        Assert.Null(EaselStore.IdOf("https://easel.drift.example/abc/board.json"));
        Assert.Null(EaselStore.IdOf(null));
        Assert.False(EaselStore.IsEaselPage("https://example.com/"));
    }

    [Fact]
    public void Each_Profile_has_a_folder_of_its_own()
    {
        Assert.NotEqual(EaselStore.RootFor("Default", _root), EaselStore.RootFor("Profile 2", _root));
        Assert.StartsWith(Path.Combine(_root, "Easels"), EaselStore.RootFor("a:b", _root));
    }

    [Fact]
    public void A_new_Easel_is_listed_with_its_title_and_saves_what_its_page_sends()
    {
        var id = EaselStore.NewId();
        EaselStore.Create(_root, id, fresh: true);
        Assert.Equal("Untitled", Assert.Single(EaselStore.List(_root)).Title);

        using var board = JsonDocument.Parse("""{"title":"Good chairs","objs":[]}""");
        EaselStore.Save(_root, id, board.RootElement);
        Assert.Equal("Good chairs", EaselStore.Find(_root, id)!.Title);

        EaselStore.Delete(_root, id);
        Assert.Empty(EaselStore.List(_root));
    }

    [Fact]
    public void Captures_wait_for_the_page_and_are_handed_over_once()
    {
        var id = EaselStore.NewId();
        EaselStore.Create(_root, id, fresh: false);
        EaselStore.Hold(_root, id, new JsonObject { ["src"] = "a.png" });
        EaselStore.Hold(_root, id, new JsonObject { ["src"] = "b.png" });
        var held = EaselStore.TakeHeld(_root, id);
        Assert.Equal(["a.png", "b.png"], held.ConvertAll(c => c["src"]!.GetValue<string>()));
        Assert.Empty(EaselStore.TakeHeld(_root, id));
    }

    [Fact]
    public void A_site_s_icon_is_named_as_the_page_names_it_and_only_for_a_plain_host()
    {
        Assert.Equal("icon-www.nike.com.png", EaselStore.IconName("www.Nike.com"));
        Assert.Equal("icon-localhost_8080.png", EaselStore.IconName("localhost:8080"));
        Assert.Null(EaselStore.IconName("../board.json"));
        Assert.Null(EaselStore.IconName("a/b"));
        Assert.Null(EaselStore.IconName(""));
        Assert.Null(EaselStore.IconName(null));
    }

    [Fact]
    public void Captures_sites_icons_are_copied_into_the_Easel_once_each()
    {
        var id = EaselStore.NewId();
        EaselStore.Create(_root, id, fresh: false);
        using var board = JsonDocument.Parse("""
            {"title":"Shoes","objs":[
              {"t":"capture","url":"https://www.nike.com/t/a"},
              {"t":"capture","url":"https://WWW.nike.com/t/b"},
              {"t":"capture","url":"http://localhost:8080/x"},
              {"t":"capture","url":"javascript:alert(1)"},
              {"t":"text","s":"https://example.com/"}]}
            """);
        EaselStore.Save(_root, id, board.RootElement);
        Assert.Equal(["www.nike.com", "localhost:8080"], EaselStore.CaptureSites(_root, id));

        var icon = Path.Combine(_root, "nike.png");
        File.WriteAllBytes(icon, [1, 2, 3]);
        Assert.True(EaselStore.KeepIcon(_root, id, "www.nike.com", icon));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(_root, id, "icon-www.nike.com.png")));
        Assert.False(EaselStore.KeepIcon(_root, id, "www.nike.com", icon)); // already there
        Assert.False(EaselStore.KeepIcon(_root, id, "example.com", Path.Combine(_root, "missing.png")));
    }

    [Fact]
    public void Only_pictures_with_names_of_the_page_s_making_are_saved()
    {
        var id = EaselStore.NewId();
        EaselStore.Create(_root, id, fresh: true);
        var png = "data:image/png;base64," + Convert.ToBase64String([1, 2, 3]);
        Assert.True(EaselStore.SavePicture(_root, id, "o5abc.png", png));
        Assert.False(EaselStore.SavePicture(_root, id, "../board.json", png));
        Assert.False(EaselStore.SavePicture(_root, id, "x.exe", png));
        Assert.False(EaselStore.SavePicture(_root, id, "o5abd.png", "data:text/html;base64,AAAA"));
        Assert.Throws<ArgumentException>(() => EaselStore.Save(_root, "../x", JsonDocument.Parse("{}").RootElement));
    }
}
