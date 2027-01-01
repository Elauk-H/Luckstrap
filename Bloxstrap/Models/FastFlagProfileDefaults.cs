using System.Text.Encodings.Web;
using System.Text.Json;

namespace Bloxstrap
{
    /// <summary>
    /// 内置 6 套性能方案的唯一数据源：供旧的配置方案页、新「性能与画质」卡片页、新首页共同使用，
    /// 避免维护两套 flag 列表导致不一致。文件名与 flag 内容与 FastFlagProfilesPage 原版保持一致。
    /// </summary>
    public static class FastFlagProfileDefaults
    {
        public static readonly string[] OrderedKeys =
        {
            "low", "balanced", "eco", "pro", "clean", "hq"
        };

        public static string KeyOf(string name)
        {
            if (name == Strings.Dlg_068) return "low";
            if (name == Strings.Dlg_071) return "balanced";
            if (name == Strings.Dlg_069) return "pro";
            if (name == Strings.FFProfiles_Preset_PowerSaver_Name) return "eco";
            if (name == Strings.FFProfiles_Preset_CleanVisuals_Name) return "clean";
            if (name == Strings.Dlg_073) return "hq";
            return "";
        }

        public static string GetTagline(string name) => KeyOf(name) switch
        {
            "low" => Strings.Perf_Tag_Low,
            "balanced" => Strings.Perf_Tag_Balanced,
            "pro" => Strings.Perf_Tag_Pro,
            "eco" => Strings.Perf_Tag_Eco,
            "clean" => Strings.Perf_Tag_Clean,
            "hq" => Strings.Perf_Tag_Hq,
            _ => ""
        };

        public static string GetProfileNote(string name) => KeyOf(name) switch
        {
            "low" => Strings.Dlg_070,
            "balanced" => Strings.Dlg_072,
            "pro" => Strings.Dlg_075,
            "eco" => Strings.FFProfiles_Preset_PowerSaver_Note,
            "clean" => Strings.FFProfiles_Preset_CleanVisuals_Note,
            "hq" => Strings.Dlg_074,
            _ => ""
        };

        public static string GetIconName(string name) => KeyOf(name) switch
        {
            "low" => "DataUsage24",
            "balanced" => "Gauge24",
            "pro" => "Flash24",
            "eco" => "Timer24",
            "clean" => "Eye24",
            "hq" => "Diamond24",
            _ => "Settings24"
        };

        public static List<FastFlagProfile> GetBuiltinProfiles()
        {
            var list = new List<FastFlagProfile>
            {
                new()
                {
                    Name = Strings.Dlg_068,
                    Note = Strings.Dlg_070,
                    SavedAt = DateTime.Now,
                    Flags = new Dictionary<string, string>
                    {
                        ["FIntRenderShadowIntensity"] = "0",
                        ["FFlagDisablePostFx"] = "True",
                        ["DFFlagTextureQualityOverrideEnabled"] = "True",
                        ["DFIntTextureQualityOverride"] = "1",
                        ["FIntTerrainArraySliceSize"] = "16"
                    }
                },
                new()
                {
                    Name = Strings.Dlg_071,
                    Note = Strings.Dlg_072,
                    SavedAt = DateTime.Now,
                    Flags = new Dictionary<string, string>
                    {
                        ["DFIntTaskSchedulerTargetFps"] = "120"
                    }
                },
                new()
                {
                    Name = Strings.Dlg_073,
                    Note = Strings.Dlg_074,
                    SavedAt = DateTime.Now,
                    Flags = new Dictionary<string, string>
                    {
                        ["DFIntTaskSchedulerTargetFps"] = "240",
                        ["FIntRenderShadowIntensity"] = "1",
                        ["DFFlagTextureQualityOverrideEnabled"] = "True",
                        ["DFIntTextureQualityOverride"] = "3",
                        ["FIntTerrainArraySliceSize"] = "512",
                        ["FIntDebugForceMSAASamples"] = "4"
                    }
                },
                new()
                {
                    Name = Strings.Dlg_069,
                    Note = Strings.Dlg_075,
                    SavedAt = DateTime.Now,
                    Flags = new Dictionary<string, string>
                    {
                        ["DFIntTaskSchedulerTargetFps"] = "240",
                        ["FIntRenderShadowIntensity"] = "0",
                        ["FFlagDisablePostFx"] = "True",
                        ["DFFlagTextureQualityOverrideEnabled"] = "True",
                        ["DFIntTextureQualityOverride"] = "1",
                        ["FIntTerrainArraySliceSize"] = "16",
                        ["FFlagDebugDisplayFPS"] = "True"
                    }
                },
                new()
                {
                    Name = Strings.FFProfiles_Preset_PowerSaver_Name,
                    Note = Strings.FFProfiles_Preset_PowerSaver_Note,
                    SavedAt = DateTime.Now,
                    Flags = new Dictionary<string, string>
                    {
                        ["DFIntTaskSchedulerTargetFps"] = "60",
                        ["FIntRenderShadowIntensity"] = "0",
                        ["FFlagDisablePostFx"] = "True",
                        ["DFFlagTextureQualityOverrideEnabled"] = "True",
                        ["DFIntTextureQualityOverride"] = "0",
                        ["FIntTerrainArraySliceSize"] = "4"
                    }
                },
                new()
                {
                    Name = Strings.FFProfiles_Preset_CleanVisuals_Name,
                    Note = Strings.FFProfiles_Preset_CleanVisuals_Note,
                    SavedAt = DateTime.Now,
                    Flags = new Dictionary<string, string>
                    {
                        ["FFlagDisablePostFx"] = "True",
                        ["FIntRenderShadowIntensity"] = "1",
                        ["DFFlagTextureQualityOverrideEnabled"] = "True",
                        ["DFIntTextureQualityOverride"] = "3"
                    }
                }
            };

            // 固定按「低配 → 均衡 → 省电 → 竞技 → 纯净 → 高画质」排序，不按写入顺序
            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < OrderedKeys.Length; i++)
                order[OrderedKeys[i]] = i;

            return list.OrderBy(p => order.TryGetValue(KeyOf(p.Name), out int idx) ? idx : 99).ToList();
        }

        public static List<string> BuildSummaryChips(FastFlagProfile profile)
        {
            var chips = new List<string>();
            var f = profile.Flags;

            if (f.TryGetValue("DFIntTaskSchedulerTargetFps", out string? fps))
                chips.Add(Strings.Perf_Tags_FPS_Value + fps);
            else
                chips.Add(Strings.Perf_Tags_FPS_Default);

            if (f.TryGetValue("DFIntTextureQualityOverride", out string? tex) && f.TryGetValue("DFFlagTextureQualityOverrideEnabled", out string? te) && te == "True")
                chips.Add(Strings.Perf_TexLevel_Value + tex);

            if (f.TryGetValue("FFlagDisablePostFx", out string? pf) && pf == "True")
                chips.Add(Strings.Perf_Tag_NoPostFx);

            if (f.TryGetValue("FIntRenderShadowIntensity", out string? sh) && sh == "0")
                chips.Add(Strings.Perf_Tag_NoShadow);

            return chips;
        }

        private static readonly JsonSerializerOptions FileJsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static void EnsureSeededInProfilesFolder()
        {
            try
            {
                SeedProfiles(Paths.Profiles);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("FastFlagProfileDefaults::EnsureSeeded", ex.Message);
            }
        }

        internal static void SeedProfiles(string directory)
        {
            Directory.CreateDirectory(directory);
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(directory, "*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                        continue;
                    string? name = root.TryGetProperty("Name", out var value) && value.ValueKind == JsonValueKind.String
                        ? value.GetString() : null;
                    existing.Add(string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(file) : name.Trim());
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    // 损坏或暂时不可读的文件也不能被预设覆盖。
                }
            }

            foreach (var profile in GetBuiltinProfiles())
            {
                if (!existing.Add(profile.Name))
                    continue;
                string name = SanitizeFileName(profile.Name);
                string path = Path.Combine(directory, name + ".json");
                for (int i = 2; File.Exists(path); i++)
                    path = Path.Combine(directory, $"{name} ({i}).json");
                WriteProfile(profile, path);
            }
        }

        internal static void WriteProfile(FastFlagProfile profile, string path, bool overwrite = false)
        {
            string directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(profile, FileJsonOptions));
                File.Move(temp, path, overwrite);
            }
            finally
            {
                File.Delete(temp);
            }
        }

        public static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            foreach (char c in invalid)
                name = name.Replace(c, '_');
            return name;
        }

        // 竞技包含低配的所有参数。仅帧率被改过、其余竞技参数仍完整时，也要识别为竞技。
        internal static FastFlagProfile? MatchBuiltin(IReadOnlyDictionary<string, object> current) =>
            GetBuiltinProfiles().OrderByDescending(p => p.Flags.Count).FirstOrDefault(p =>
                p.Flags.All(pair => current.TryGetValue(pair.Key, out object? value) &&
                    (string.Equals(value?.ToString(), pair.Value, StringComparison.OrdinalIgnoreCase) ||
                     (pair.Key == "DFIntTaskSchedulerTargetFps" && KeyOf(p.Name) == "pro" &&
                      !string.IsNullOrWhiteSpace(value?.ToString())))));

        internal static Dictionary<string, object> BuildFlags(FastFlagProfile profile,
            IReadOnlyDictionary<string, object> current, bool replaceAll)
        {
            var next = new Dictionary<string, object>(StringComparer.Ordinal);
            if (!replaceAll)
            {
                // 性能页只替换能识别出的上一套预设，不清空用户的其他参数。
                var previous = MatchBuiltin(current);
                foreach (var pair in current)
                {
                    if (previous is not null && previous.Flags.TryGetValue(pair.Key, out string? original) &&
                        string.Equals(pair.Value?.ToString(), original, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (pair.Value is not null)
                        next.Add(pair.Key, pair.Value);
                }
            }

            foreach (var pair in profile.Flags)
                next[pair.Key] = pair.Value;

            void SetDefault(string key, string fallback)
            {
                if (!next.TryGetValue(key, out object? value) || string.IsNullOrEmpty(value?.ToString()))
                    next[key] = fallback;
            }
            SetDefault(FastFlagManager.PresetFlags["Network.Log"], "7");
            SetDefault(FastFlagManager.PresetFlags["Rendering.ManualFullscreen"], "False");
            return next;
        }

        public static void ApplyToFastFlags(FastFlagProfile profile) =>
            SaveFlags(App.FastFlags, BuildFlags(profile, App.FastFlags.Prop, replaceAll: false));

        internal static void SaveFlags(FastFlagManager manager, Dictionary<string, object> next)
        {
            var previous = manager.Prop;
            var original = manager.OriginalProp;
            try
            {
                manager.Prop = next;
                manager.Save();
                if (!manager.LastSaveSucceeded)
                    throw new IOException(string.Format(Strings.Bootstrapper_JsonManagerSaveFailed, manager.ClassName, manager.FileLocation));
            }
            catch
            {
                manager.Prop = previous;
                manager.OriginalProp = original;
                throw;
            }
        }
    }
}
