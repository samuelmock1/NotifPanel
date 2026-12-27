using System.Diagnostics;
using System.Windows.Threading;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Developer check: how much memory the waiting panel needs with a number of made-up cards.</summary>
internal static class MemoryCheck
{
    public static async Task<string> RunAsync(AppHost host, int cards)
    {
        for (var i = 0; i < cards; i++)
            host.Center.Add(new() { Key = $"memory-{i}", SourceApp = NoticeParser.IPhone, App = (i % 4) switch { 0 => "Instagram", 1 => "Messages", 2 => "Discord", _ => "Mail" },
                Title = $"Person {i % 9}", Text = $"Made-up message number {i}, long enough to go over two lines like many real ones do 🙂", Time = DateTimeOffset.Now.AddMinutes(-i), IsDemo = true, IsBacklog = true });
        host.Panel.Park();
        await Task.Delay(4000);
        await host.Panel.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var vm = host.PanelVm;
        int Drawn() => vm.Groups.Sum(g => g.Drawn.Count);
        async Task Settle() => await host.Panel.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var note = "";
        var atFirst = Drawn();
        if (cards > 100)
        {
            host.Panel.SlideIn();
            await Settle();
            var answering = vm.Groups[^1].Cards[^1];
            vm.DrawUpTo(vm.Groups[^1], null);
            host.Panel.Reveal(answering);
            await Settle();
            note = $" Last card found {vm.Groups[^1].Drawn.Contains(answering)}.";
            answering.IsReplying = true;
            host.Panel.SlideOut();
            await Task.Delay(500);
            await Settle();
            note += $" Kept while answering {vm.Groups[^1].Drawn.Contains(answering)}.";
            answering.IsReplying = false;
            host.Panel.Reach = 0;
            vm.DrawUpTo(vm.Groups[^1], null);
            vm.DrawFewer();
            await Settle();
            note += $" Back to {Drawn()} after closing.";
            host.Panel.SlideIn();
            await Settle();
            var steps = 0;
            for (; steps < 60 && Drawn() < host.Center.Visible.Count; steps++) { host.Panel.Reach = host.Panel.Reach; await Settle(); }
            note += $" Scrolling draws all {Drawn() == host.Center.Visible.Count} in {steps} steps.";
            host.Panel.SlideOut();
            await Task.Delay(500);
            await Settle();
            note += $" Closed again: {Drawn()}.";
        }
        using var me = Process.GetCurrentProcess();
        var before = me.PrivateMemorySize64;
        var committed = GC.GetGCMemoryInfo().TotalCommittedBytes;
        var clock = Stopwatch.StartNew();
        AppHost.Tidy();
        var pause = clock.ElapsedMilliseconds;
        me.Refresh();
        var after = me.PrivateMemorySize64;
        var live = GC.GetTotalMemory(forceFullCollection: true);
        return $"{cards} cards, {host.Center.Visible.Count} visible, {atFirst} drawn at first.{note} Private {before >> 20} MB, of which reserved for our data {committed >> 20} MB, really in use {live >> 20} MB; after tidying for {pause} ms: private {after >> 20} MB\nFinished";
    }
}
