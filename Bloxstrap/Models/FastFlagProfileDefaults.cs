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
                Directory.CreateDirectory(Paths.Profiles);
                var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string file in Directory.GetFiles(Paths.Profiles, "*.json"))
                {
                    try
                    {
                        var p = JsonSerializer.Deserialize<FastFlagProfile>(File.ReadAllText(file));
                        if (p?.Name is not null)
                            existing.Add(p.Name);
                    }
                    catch { }
                }

                foreach (var profile in GetBuiltinProfiles())
                {
                    if (existing.Contains(profile.Name))
                        continue;

                    string filePath = Path.Combine(Paths.Profiles, SanitizeFileName(profile.Name) + ".json");
                    File.WriteAllText(filePath, JsonSerializer.Serialize(profile, FileJsonOptions));
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("FastFlagProfileDefaults::EnsureSeeded", ex.Message);
            }
        }

        public static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            foreach (char c in invalid)
                name = name.Replace(c, '_');
            return name;
        }

        /// <summary>
        /// 应用整套预设方案到 ClientAppSettings.json（与 FastFlagProfilesPage.ApplyFlags 行为一致：
        /// 保留基础 FLogNetwork=7 和 ManualFullscreen=False），立即落盘
        /// </summary>
        public static void ApplyToFastFlags(FastFlagProfile profile)
        {
            var next = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var pair in profile.Flags)
                next[pair.Key] = pair.Value;

            next[FastFlagManager.PresetFlags["Network.Log"]] = "7";
            next[FastFlagManager.PresetFlags["Rendering.ManualFullscreen"]] = "False";

            App.FastFlags.Prop = next;
            App.FastFlags.Save();
        }
    }
}
