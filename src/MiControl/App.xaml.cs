using System.Text.Json;
using Microsoft.UI.Xaml;

namespace SukaControl;

public sealed partial class App : Application
{
    readonly string[] args;
    readonly bool startup;
    FluentWindow? window;
    UserSession? session;

    public App(string[] args, bool startup)
    {
        this.args = args;
        this.startup = startup;
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Store.Log(e.Exception.ToString());
            NativeMessageBox.Show(L.Error(e.Exception), "SukaControl");
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs launchArgs)
    {
        try
        {
            LaunchCore();
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "startup-error.log"), ex.ToString()); } catch { }
            Store.Log(ex.ToString());
            if (!args.Contains("--screenshot")) NativeMessageBox.Show(ex.ToString(), "SukaControl");
            Exit();
        }
    }

    void LaunchCore()
    {
        window = new FluentWindow();
        session = new UserSession(command =>
        {
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!window.DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    if (command == 1) window.Restore();
                    else if (command == 4) await window.RunF7();
                    else await window.Exit(command == 3);
                    tcs.TrySetResult();
                }
                catch (Exception ex) { tcs.TrySetException(ex); }
            })) tcs.TrySetResult();
            return tcs.Task;
        });
        window.Closed += (_, _) => { session?.Dispose(); session = null; };

        if (args.Contains("--perform-f7"))
            window.DispatcherQueue.TryEnqueue(async () => { await window.HardwareReady; await window.RunF7(); });

        if (args.Contains("--test-performance-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; var result = await window.TestPerformanceUI(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "performance-ui-test.json"), JsonSerializer.Serialize(result, Store.Json)); await window.Exit(); });
        if (args.Contains("--test-lighting-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; var result = await window.TestLightingUI(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "lighting-ui-test.json"), JsonSerializer.Serialize(result, Store.Json)); await window.Exit(); });
        if (args.Contains("--test-lighting-off-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; var result = await window.TestLightingOffUI(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "lighting-off-ui-test.json"), JsonSerializer.Serialize(result, Store.Json)); await window.Exit(); });
        if (args.Contains("--test-software-lighting-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; var result = await window.TestSoftwareLightingUI(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "software-lighting-ui-test.json"), JsonSerializer.Serialize(result, Store.Json)); await window.Exit(); });
        if (args.Contains("--test-lighting-readback-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; var result = await window.TestLightingReadbackUI(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "lighting-readback-ui-test.json"), JsonSerializer.Serialize(result, Store.Json)); await window.Exit(); });
        if (args.Contains("--test-audio-lighting-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; var result = await window.TestAudioLightingUI(); File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "audio-lighting-ui-test.json"), JsonSerializer.Serialize(result, Store.Json)); await window.Exit(); });
        if (args.Contains("--test-disabled-lighting-ui"))
            window.WhenLoaded(async () => { await window.HardwareReady; File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "disabled-lighting-ui-test.json"), JsonSerializer.Serialize(window.TestDisabledLightingUI(), Store.Json)); await window.Exit(); });
        if (args.Contains("--screenshot"))
            window.WhenLoaded(async () =>
            {
                await Task.Delay(3500);
                string page = args.SkipWhile(x => x != "--page").Skip(1).FirstOrDefault() ?? "monitor";
                window.SelectPage(page);
                await Task.Delay(300);
                await window.SavePreview(Path.Combine(AppContext.BaseDirectory, "preview-" + L.Language + "-" + page + ".png"));
                await window.Exit();
            });

        if (startup) window.StartInTray();
        else window.Activate();
    }
}
