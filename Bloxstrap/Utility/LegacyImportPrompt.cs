using System.Windows;

namespace Bloxstrap.Utility
{
    /// <summary>
    /// Shared UI helper for importing Corestrap / Bloxstrap settings into Luckstrap.
    /// Also schedules a one-time prompt on interactive launches when an old install is detected.
    /// </summary>
    public static class LegacyImportPrompt
    {
        private const string MarkerFileName = ".legacy_import_prompted";

        private static string MarkerPath => Path.Combine(Paths.Base, MarkerFileName);

        public static bool ShouldPromptFirstRun()
        {
            try
            {
                if (!Paths.Initialized || File.Exists(MarkerPath))
                    return false;

                var sources = LegacyConfigImporter.DetectSources(Paths.LocalAppData, Paths.Base);
                return sources.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        public static void MarkPrompted()
        {
            try
            {
                Directory.CreateDirectory(Paths.Base);
                File.WriteAllText(MarkerPath, DateTime.UtcNow.ToString("O"));
            }
            catch { }
        }

        public static void ScheduleFirstRunPrompt()
        {
            try
            {
                var app = Application.Current;
                if (app is null)
                    return;

                app.Dispatcher.BeginInvoke(new Action(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(2.5));
                    try
                    {
                        if (!ShouldPromptFirstRun())
                            return;

                        PromptImport(askConfirm: true, markOnClose: true);
                    }
                    catch (Exception ex)
                    {
                        App.Logger.WriteException("LegacyImportPrompt::FirstRun", ex);
                    }
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            catch { }
        }

        public static void PromptImport(bool askConfirm, bool markOnClose)
        {
            var sources = LegacyConfigImporter.DetectSources(Paths.LocalAppData, Paths.Base);

            if (sources.Count == 0)
            {
                Frontend.ShowMessageBox(Strings.Menu_Bloxstrap_Import_NoneFound, MessageBoxImage.Information);
                if (markOnClose) MarkPrompted();
                return;
            }

            string srcNames = string.Join(", ", sources.Select(s => Path.GetFileName(s)));
            if (askConfirm)
            {
                var choice = Frontend.ShowMessageBox(
                    String.Format(Strings.Menu_Bloxstrap_Import_Confirm, srcNames),
                    MessageBoxImage.Question,
                    MessageBoxButton.YesNo);

                if (choice != MessageBoxResult.Yes)
                {
                    if (markOnClose) MarkPrompted();
                    return;
                }
            }

            var live = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in App.FastFlags.Prop)
                live[kv.Key] = kv.Value?.ToString() ?? "";

            var res = LegacyConfigImporter.RunImport(sources, Paths.Base, live);

            foreach (var kv in live)
            {
                if (App.FastFlags.GetValue(kv.Key) != kv.Value)
                    App.FastFlags.SetValue(kv.Key, kv.Value);
            }

            App.FastFlags.Save();
            if (markOnClose) MarkPrompted();

            App.Logger.WriteLine("LegacyImportPrompt", $"Imported from {srcNames}: +{res.FlagsAdded} / ~{res.FlagsUpdated} flags, {res.ModFilesCopied} mod files copied");

            Frontend.ShowMessageBox(
                String.Format(Strings.Menu_Bloxstrap_Import_Done, res.FlagsAdded, res.FlagsUpdated, res.ModFilesCopied, res.ModFilesSkipped),
                MessageBoxImage.Information);
        }
    }
}
