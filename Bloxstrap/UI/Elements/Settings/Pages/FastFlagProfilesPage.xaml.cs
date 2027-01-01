using System.Collections.ObjectModel;
using System.Text.Encodings.Web;
using System.Windows;
using System.Windows.Controls;

using Microsoft.Win32;
using static Bloxstrap.FastFlagProfileDefaults;

// 不能用 using Wpf.Ui.Controls，那边也有个 MessageBox，会跟 System.Windows.MessageBox 撞名
using InfoBarSeverity = Wpf.Ui.Controls.InfoBarSeverity;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>左侧列表的一行。每次改动都重建整个列表，所以不需要 INotifyPropertyChanged。</summary>
    public class ProfileListItem
    {
        public string Name { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public string FilePath { get; set; } = "";
        public FastFlagProfile Profile { get; set; } = new();
    }

    /// <summary>DataGrid 的一行。保存时从这个集合反推字典，避免两套数据互相追。</summary>
    public class FastFlagRow
    {
        public string Name { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>
    /// 配置方案页：把整套 FastFlags 存成命名方案，一键切换、导入导出。
    /// 方案文件放在 Profiles 目录下，跟真正生效的 ClientAppSettings.json 分开。
    /// </summary>
    public partial class FastFlagProfilesPage
    {
        private static readonly JsonSerializerOptions WriteOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // 中文名字别转成 \uXXXX
        };

        private readonly ObservableCollection<ProfileListItem> _items = new();
        private readonly ObservableCollection<FastFlagRow> _rows = new();

        private ProfileListItem? _selected;

        public FastFlagProfilesPage()
        {
            InitializeComponent();
            ProfileList.ItemsSource = _items;
            FlagGrid.ItemsSource = _rows;
            Loaded += (_, _) => { SeedBuiltinPresets(); Reload(); };
        }

        // ── 列表 / 读取 ────────────────────────────────────────────────

        private void Reload(string? selectPath = null)
        {
            string? keep = selectPath ?? _selected?.FilePath;

            // 保存或确认丢弃后重建列表，清空和重新选中都不是用户切换。
            _selected = null;
            _items.Clear();

            try
            {
                Directory.CreateDirectory(Paths.Profiles);

                foreach (var file in Directory.GetFiles(Paths.Profiles, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var profile = ReadProfile(file);
                    if (profile is null)
                        continue;

                    _items.Add(new ProfileListItem
                    {
                        Name = profile.Name,
                        Subtitle = String.Format(Strings.DlgF_ProfileMeta, profile.Flags.Count, profile.SavedAt),
                        FilePath = file,
                        Profile = profile
                    });
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("FastFlagProfiles::Reload", ex.ToString());
                Warn(Strings.Dlg_037, ex.Message);
            }

            ListHeader.Text = String.Format(Strings.DlgF_ProfileList, _items.Count);

            if (_items.Count == 0)
            {
                ClearEditor();
                return;
            }

            ProfileList.SelectedItem = _items.FirstOrDefault(i => string.Equals(i.FilePath, keep, StringComparison.OrdinalIgnoreCase)) ?? _items[0];
        }

        private void OnProfileSelected(object sender, SelectionChangedEventArgs e)
        {
            // 取消后恢复选中项也会触发 SelectionChanged，不能重新加载并覆盖草稿。
            if (ReferenceEquals(ProfileList.SelectedItem, _selected))
                return;

            if (ProfileList.SelectedItem is not ProfileListItem item || !CanLeaveProfile())
            {
                ProfileList.SelectedItem = _selected;
                return;
            }

            ShowProfile(item);
        }

        internal bool CanLeaveProfile()
        {
            if (_selected is null)
                return true;

            if (!CommitGridEdits())
                return false;

            if (!HasDraftChanges(_selected.Profile, NameBox.Text, NoteBox.Text, _rows))
                return true;

            string message = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"
                ? $"方案“{_selected.Name}”有未保存的更改。要丢弃这些更改吗？"
                : $"Discard unsaved changes to the profile “{_selected.Name}”?";
            return MessageBox.Show(Window.GetWindow(this), message, Strings.Nav_Profiles,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        internal static bool HasDraftChanges(FastFlagProfile saved, string name, string note, IReadOnlyCollection<FastFlagRow> rows)
        {
            if (name != saved.Name || note != saved.Note || rows.Count != saved.Flags.Count)
                return true;

            // 未填完或重名的行也属于改动，不能依赖通过保存校验的草稿。
            var remaining = new Dictionary<string, string>(saved.Flags, StringComparer.Ordinal);
            return rows.Any(row => string.IsNullOrEmpty(row.Name) ||
                !remaining.Remove(row.Name, out string? value) || row.Value != value);
        }

        private void ShowProfile(ProfileListItem item)
        {
            _selected = item;

            NameBox.Text = item.Profile.Name;
            NoteBox.Text = item.Profile.Note;

            _rows.Clear();
            foreach (var pair in item.Profile.Flags.OrderBy(p => p.Key, StringComparer.Ordinal))
                _rows.Add(new FastFlagRow { Name = pair.Key, Value = pair.Value });
        }

        private void ClearEditor()
        {
            _selected = null;
            NameBox.Text = "";
            NoteBox.Text = "";
            _rows.Clear();
        }

        // ── 增删改 ────────────────────────────────────────────────────

        private void OnCreateBlank(object sender, RoutedEventArgs e)
        {
            try
            {
                var profile = new FastFlagProfile
                {
                    Name = NextName(Strings.Dlg_038),
                    SavedAt = DateTime.Now
                };

                if (!CanLeaveProfile())
                    return;

                string path = MakeFilePath(profile.Name);
                WriteProfile(profile, path);
                Reload(path);

                Info(Strings.Dlg_039, Strings.Dlg_040, InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::CreateBlank", ex);
            }
        }

        private void OnSnapshotCurrent(object sender, RoutedEventArgs e)
        {
            try
            {
                var flags = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var pair in App.FastFlags.Prop)
                    flags[pair.Key] = pair.Value?.ToString() ?? "";

                if (flags.Count == 0)
                {
                    Warn(Strings.Dlg_041, Strings.Dlg_042);
                    return;
                }

                var profile = new FastFlagProfile
                {
                    Name = NextName(String.Format(Strings.DlgF_ConfigName, DateTime.Now)),
                    Note = Strings.Dlg_043,
                    SavedAt = DateTime.Now,
                    Flags = flags
                };

                if (!CanLeaveProfile())
                    return;

                string path = MakeFilePath(profile.Name);
                WriteProfile(profile, path);
                Reload(path);

                Info(Strings.Dlg_044, String.Format(Strings.DlgF_SnapshotSaved, flags.Count, profile.Name), InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Snapshot", ex);
            }
        }

        private void OnSaveProfile(object sender, RoutedEventArgs e)
        {
            var profile = ReadDraft();
            if (profile is not null && SaveDraft(profile))
                Info(Strings.Dlg_049, String.Format(Strings.DlgF_SavedDetail, profile.Name, profile.Flags.Count), InfoBarSeverity.Success);
        }

        private bool SaveDraft(FastFlagProfile profile)
        {
            string oldPath = _selected!.FilePath;
            try
            {
                string newPath = MakeFilePath(profile.Name, oldPath);
                bool renamed = !string.Equals(newPath, oldPath, StringComparison.OrdinalIgnoreCase);
                WriteProfile(profile, newPath, overwrite: !renamed);
                if (renamed)
                    File.Delete(oldPath);

                Reload(newPath);
                return true;
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Save", ex);
                return false;
            }
        }

        private void OnDeleteProfile(object sender, RoutedEventArgs e)
        {
            if (_selected is null)
            {
                Warn(Strings.Dlg_045, Strings.Dlg_046);
                return;
            }

            var confirm = MessageBox.Show(
                String.Format(Strings.DlgF_ProfileDeleteConfirm, _selected.Profile.Name),
                Strings.Dlg_050,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
                return;

            try
            {
                File.Delete(_selected.FilePath);
                _selected = null;
                Reload();
                Info(Strings.Dlg_033, Strings.Dlg_051, InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Delete", ex);
            }
        }

        private void OnAddRow(object sender, RoutedEventArgs e)
        {
            if (_selected is null)
            {
                Warn(Strings.Dlg_045, Strings.Dlg_046);
                return;
            }

            var row = new FastFlagRow();
            _rows.Add(row);
            FlagGrid.SelectedItem = row;
            FlagGrid.ScrollIntoView(row);
        }

        private void OnDeleteRows(object sender, RoutedEventArgs e)
        {
            var selected = FlagGrid.SelectedItems.Cast<FastFlagRow>().ToList();

            if (selected.Count == 0)
            {
                Warn(Strings.Dlg_052, Strings.Dlg_053);
                return;
            }

            foreach (var row in selected)
                _rows.Remove(row);
        }

        // ── 导入导出 ──────────────────────────────────────────────────

        private void OnImport(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = Strings.Dlg_054,
                Filter = Strings.Dlg_055
            };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                string json = File.ReadAllText(dialog.FileName);
                var profile = ParseProfile(json, Path.GetFileNameWithoutExtension(dialog.FileName));

                if (profile is null || profile.Flags.Count == 0)
                {
                    Warn(Strings.Dlg_056, Strings.Dlg_057);
                    return;
                }

                profile.Name = NextName(profile.Name);
                profile.SavedAt = DateTime.Now;

                if (!CanLeaveProfile())
                    return;

                string path = MakeFilePath(profile.Name);
                WriteProfile(profile, path);
                Reload(path);

                Info(Strings.Dlg_058, String.Format(Strings.DlgF_Imported, profile.Name, profile.Flags.Count), InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Import", ex);
            }
        }

        private void OnExport(object sender, RoutedEventArgs e)
        {
            var profile = ReadDraft();
            if (profile is null)
                return;

            var flags = profile.Flags;
            if (flags.Count == 0)
            {
                Warn(Strings.Dlg_059, Strings.Dlg_060);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = Strings.Dlg_061,
                Filter = Strings.Dlg_062,
                FileName = SafeFileName(NameBox.Text.Trim()) + ".json"
            };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                // 导出成标准的 ClientAppSettings.json 格式，别人拿到可以直接丢进 Modifications 目录用
                File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(flags, WriteOptions));
                Info(Strings.Dlg_063, String.Format(Strings.DlgF_Exported, flags.Count, dialog.FileName), InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Export", ex);
            }
        }

        // ── 应用 ──────────────────────────────────────────────────────

        private void OnApply(object sender, RoutedEventArgs e)
        {
            var profile = ReadDraft();
            if (profile is null)
                return;

            if (profile.Flags.Count == 0)
            {
                Warn(Strings.Dlg_059, Strings.Dlg_064);
                return;
            }

            var next = FastFlagProfileDefaults.BuildFlags(profile, App.FastFlags.Prop, replaceAll: true);
            var confirm = MessageBox.Show(
                String.Format(Strings.DlgF_ApplyConfirm, profile.Name, App.FastFlags.Prop.Count, next.Count, Strings.Dlg_065),
                Strings.Dlg_066,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (confirm != MessageBoxResult.Yes || !SaveDraft(profile))
                return;

            try
            {
                FastFlagProfileDefaults.SaveFlags(App.FastFlags, next);
                (Window.GetWindow(this) as MainWindow)?.MarkFlagsSaved();
                Info(Strings.Dlg_067, String.Format(Strings.DlgF_Applied, profile.Name, next.Count), InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Apply", ex);
            }
        }

        // ── 读写文件 ──────────────────────────────────────────────────

        private bool CommitGridEdits()
        {
            if (FlagGrid.CommitEdit(DataGridEditingUnit.Cell, true) && FlagGrid.CommitEdit(DataGridEditingUnit.Row, true))
                return true;

            Warn(Strings.Dlg_036, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"
                ? "请先完成当前单元格的编辑。" : "Finish editing the current cell first.");
            return false;
        }

        private FastFlagProfile? ReadDraft()
        {
            if (_selected is null)
            {
                Warn(Strings.Dlg_045, Strings.Dlg_046);
                return null;
            }

            if (!CommitGridEdits())
                return null;

            try
            {
                return CreateDraft(NameBox.Text, NoteBox.Text, _items.Where(i => i != _selected).Select(i => i.Name), _rows);
            }
            catch (InvalidDataException ex)
            {
                Warn(Strings.Dlg_036, ex.Message);
                return null;
            }
        }

        internal static FastFlagProfile CreateDraft(string name, string note, IEnumerable<string> otherNames, IEnumerable<FastFlagRow> rows)
        {
            name = name.Trim();
            if (name.Length == 0)
                throw new InvalidDataException(Strings.Dlg_047);
            if (otherNames.Any(other => string.Equals(other.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException(string.Format(Strings.DlgF_NameTaken, name));

            var profile = new FastFlagProfile { Name = name, Note = note.Trim() };
            foreach (var row in rows)
                AddFlag(profile.Flags, row.Name, (row.Value ?? "").Trim());
            return profile;
        }

        private static void AddFlag(Dictionary<string, string> flags, string name, string value)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException($"{Strings.FFProfiles_FlagName}: {Strings.Dlg_028}");
            if (!flags.TryAdd(name.Trim(), value))
                throw new InvalidDataException($"{name.Trim()}: {Strings.Menu_FastFlagEditor_AlreadyExists}");
        }

        private static FastFlagProfile? ReadProfile(string path)
        {
            try
            {
                return ParseProfile(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("FastFlagProfiles::ReadProfile", $"{path}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 两种格式都认：我们自己的 { Name / Note / Flags }，和裸的 ClientAppSettings.json。
        /// 判断依据是有没有 Flags 这个对象属性——直接 Deserialize 的话裸配置会被解析成空方案，静默失败。
        /// </summary>
        internal static FastFlagProfile? ParseProfile(string json, string fallbackName)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return null;

            var profile = new FastFlagProfile { Name = fallbackName };

            if (root.TryGetProperty("Flags", out var flagsElement))
            {
                if (flagsElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException(Strings.Dlg_057);

                if (root.TryGetProperty("Name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String)
                    profile.Name = nameElement.GetString() ?? fallbackName;

                if (root.TryGetProperty("Note", out var noteElement) && noteElement.ValueKind == JsonValueKind.String)
                    profile.Note = noteElement.GetString() ?? "";

                if (root.TryGetProperty("SavedAt", out var savedElement) && savedElement.ValueKind == JsonValueKind.String
                    && DateTime.TryParse(savedElement.GetString(), out DateTime savedAt))
                    profile.SavedAt = savedAt;

                ReadFlags(flagsElement, profile.Flags);
            }
            else
            {
                ReadFlags(root, profile.Flags);
            }

            profile.Name = string.IsNullOrWhiteSpace(profile.Name) ? fallbackName.Trim() : profile.Name.Trim();
            if (profile.Name.Length == 0)
                throw new InvalidDataException(Strings.Dlg_047);

            return profile;
        }

        private static void ReadFlags(JsonElement obj, Dictionary<string, string> into)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                string? value = prop.Value.ValueKind switch
                {
                    JsonValueKind.String => prop.Value.GetString(),
                    JsonValueKind.Number => prop.Value.GetRawText(),
                    JsonValueKind.True => "True",
                    JsonValueKind.False => "False",
                    JsonValueKind.Null => null,
                    _ => prop.Value.GetRawText()
                };

                if (value is not null)
                    AddFlag(into, prop.Name, value);
            }
        }

        private string MakeFilePath(string name, string? exceptPath = null)
        {
            string safe = SafeFileName(name);
            string path = Path.Combine(Paths.Profiles, safe + ".json");

            int suffix = 2;
            while (File.Exists(path) && !string.Equals(path, exceptPath, StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(Paths.Profiles, $"{safe} ({suffix++}).json");

            return path;
        }

        private static string SafeFileName(string name)
        {
            string safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();

            if (safe.Length == 0)
                safe = "profile";

            // 文件名太长 Windows 会炸，留点余量
            if (safe.Length > 60)
                safe = safe.Substring(0, 60).Trim();

            return safe;
        }

        private string NextName(string baseName)
        {
            var taken = new HashSet<string>(_items.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);

            if (!taken.Contains(baseName))
                return baseName;

            int index = 2;
            while (taken.Contains($"{baseName} {index}"))
                index++;

            return $"{baseName} {index}";
        }

        // ── 首次运行时塞几套预设 ──────────────────────────────────────

        private void SeedBuiltinPresets()
        {
            try
            {
                if (Directory.Exists(Paths.Profiles))
                    UpgradeBuiltinPresets();
                SeedProfiles(Paths.Profiles);
            }
            catch (Exception ex)
            {
                Fail("FastFlagProfiles::Seed", ex);
            }
        }

        /// <summary>
        /// 之前那版「低配流畅」带了 60 帧上限和两个 debug flag，装过的人
        /// Profiles 目录里存的还是旧内容，光改上面的定义对他们不生效。
        /// 这里只换「跟旧版一模一样」的文件，用户自己动过一个字的都不碰
        /// </summary>
        private static void UpgradeBuiltinPresets()
        {
            var current = GetBuiltinProfiles().ToDictionary(profile => profile.Name, profile => profile);

            foreach (string file in Directory.GetFiles(Paths.Profiles, "*.json"))
            {
                FastFlagProfile? existing = ReadProfile(file);

                if (existing is null
                    || !current.TryGetValue(existing.Name, out FastFlagProfile? updated)
                    || !LegacyBuiltinPresets.TryGetValue(existing.Name, out var legacy)
                    || !SameFlags(existing.Flags, legacy))
                    continue;

                updated.Note = existing.Note;
                WriteProfile(updated, file, overwrite: true);
                App.Logger.WriteLine("FastFlagProfiles::Upgrade", $"Updated builtin preset {existing.Name}");
            }
        }

        private static bool SameFlags(Dictionary<string, string> left, Dictionary<string, string> right)
        {
            if (left.Count != right.Count)
                return false;

            foreach (var pair in right)
            {
                if (!left.TryGetValue(pair.Key, out string? value) || value != pair.Value)
                    return false;
            }

            return true;
        }

        // 旧版内置预设的原样内容，只用来判断「这份文件用户有没有动过」。
        // 跟当前定义不一样的说明用户改过了，升级时跳过
        private static readonly Dictionary<string, Dictionary<string, string>> LegacyBuiltinPresets = new()
        {
            [Strings.Dlg_068] = new()
            {
                ["DFIntTaskSchedulerTargetFps"] = "60",
                ["FIntRenderShadowIntensity"] = "0",
                ["FFlagDisablePostFx"] = "True",
                ["DFFlagTextureQualityOverrideEnabled"] = "True",
                ["DFIntTextureQualityOverride"] = "0",
                ["FIntTerrainArraySliceSize"] = "4",
                ["DFIntDebugFRMQualityLevelOverride"] = "1",
                ["FFlagDebugSkyGray"] = "True"
            },
            [Strings.Dlg_069] = new()
            {
                ["DFIntTaskSchedulerTargetFps"] = "240",
                ["FIntRenderShadowIntensity"] = "0",
                ["FFlagDisablePostFx"] = "True",
                ["DFFlagTextureQualityOverrideEnabled"] = "True",
                ["DFIntTextureQualityOverride"] = "1",
                ["FIntTerrainArraySliceSize"] = "16",
                ["DFIntDebugFRMQualityLevelOverride"] = "3",
                ["FFlagDebugDisplayFPS"] = "True"
            }
        };

        // ── 提示 ──────────────────────────────────────────────────────

        private void OnRefresh(object sender, RoutedEventArgs e)
        {
            if (CanLeaveProfile())
                Reload();
        }

        private void Info(string title, string message, InfoBarSeverity severity)
        {
            StatusBar.Title = title;
            StatusBar.Message = message;
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }

        private void Warn(string title, string message) => Info(title, message, InfoBarSeverity.Warning);

        private void Fail(string ident, Exception ex)
        {
            App.Logger.WriteLine(ident, ex.ToString());
            Info(Strings.Dlg_036, ex.Message, InfoBarSeverity.Error);
        }
    }
}
