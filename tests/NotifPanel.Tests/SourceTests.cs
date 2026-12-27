using NotifPanel.Core;

namespace NotifPanel.Tests;

public class SourceTests
{
    private static readonly string[] Apps = NoticeParser.DefaultPhoneApps;

    [Fact]
    public void Phone_app_name_is_found_first_or_last()
    {
        Assert.Equal(("Instagram", "Trip", "Jake: hi"), NoticeParser.Parse("Phone Link", ["Instagram", "Trip", "Jake: hi"], Apps));
        Assert.Equal(("Instagram", "Trip", "Jake: hi"), NoticeParser.Parse("Phone Link", ["Trip", "Jake: hi", "Instagram"], Apps));
    }

    [Fact]
    public void Unknown_layouts_stay_under_the_source_app()
    {
        Assert.Equal(("Phone Link", "Mum", "hi"), NoticeParser.Parse("Phone Link", ["Mum", "hi"], Apps));
        Assert.Equal(("Phone Link", "Phone", "hi"), NoticeParser.Parse("Phone Link", ["Phone", "hi"], Apps));
        Assert.Equal(("Outlook PC", "Mail", "a\nb"), NoticeParser.Parse("Outlook PC", ["Mail", "a", "b"], Apps));
        Assert.Equal(("X PC", "", ""), NoticeParser.Parse("X PC", [], Apps));
    }

    [Fact]
    public void Demo_sends_a_backlog_then_new_ones()
    {
        using var demo = new DemoSource(TimeSpan.FromHours(1));
        var got = new List<Notice>();
        demo.Arrived += got.Add;
        demo.Start();
        Assert.All(got, n => Assert.True(n.IsBacklog));
        var before = got.Count;
        demo.SendOne();
        Assert.Equal(before + 1, got.Count);
        Assert.False(got[^1].IsBacklog);
        Assert.Equal(got.Count, got.Select(n => n.Key).Distinct().Count());
        Assert.Contains(got, n => n.App == "Instagram" && n.Text.StartsWith("Anish:"));
    }

    [Fact]
    public void Broken_json_is_kept_and_defaults_are_used()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "s.json");
        var file = new JsonFile<AppSettings>(path);
        file.Save(new AppSettings { Source = SourceKind.Windows, PhoneApps = ["Ünï"] });
        Assert.Equal(SourceKind.Windows, file.Load().Source);
        Assert.Equal(["Ünï"], file.Load().PhoneApps);
        File.WriteAllText(path, "{ nope");
        Assert.Equal(SourceKind.Demo, file.Load().Source);
        Assert.True(File.Exists(path + ".broken"));
    }
}
