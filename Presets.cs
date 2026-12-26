using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace SlingTest;

internal static class Presets
{
    private static readonly string Folder = Path.Combine(BepInEx.Paths.ConfigPath, "SlingPresets");

    private static readonly HashSet<string> Sections = new HashSet<string>
    {
        "2. Position (from view)", "3. Torso position", "5. Collision", "6. Crouch adjustment",
        "7. Sway", "8. Prone", "9. Movement", "10. Weapon position", "11. Weapon rotation"
    };

    private static ConfigFile _config;
    private static ManualLogSource _log;
    private static string[] _files = new string[0];
    private static float _nextScan;
    private static string _status = "";

    public static void Setup(ConfigFile config, ManualLogSource log)
    {
        _config = config;
        _log = log;
        config.Bind("12. Presets", "Preset name", "my preset", new ConfigDescription(
            "Export or import position settings. Only use presets from people you trust.",
            null,
            new ConfigurationManagerAttributes { CustomDrawer = Draw, HideDefaultButton = true }));
    }

    private static void Draw(ConfigEntryBase entry)
    {
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true));

        string name = GUILayout.TextField((string)entry.BoxedValue, 40);
        if (name != (string)entry.BoxedValue) entry.BoxedValue = name;

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Export")) Export(name);
        if (GUILayout.Button("Import")) Import(name);
        GUILayout.EndHorizontal();

        if (Time.realtimeSinceStartup >= _nextScan) Scan();
        foreach (string file in _files)
        {
            if (GUILayout.Button(file)) entry.BoxedValue = file; // click to pick, then Import
        }

        if (_status.Length > 0) GUILayout.Label(_status);
        GUILayout.EndVertical();
    }

    private static void Scan()
    {
        _nextScan = Time.realtimeSinceStartup + 2f;
        _files = Directory.Exists(Folder)
            ? Directory.GetFiles(Folder, "*.sling").Select(Path.GetFileNameWithoutExtension).ToArray()
            : new string[0];
    }

    // Strips anything that could point outside the preset folder
    private static string PathFor(string name)
    {
        string safe = new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_').ToArray()).Trim();
        return Path.Combine(Folder, (safe.Length == 0 ? "preset" : safe) + ".sling");
    }

    private static void Export(string name)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            IEnumerable<string> lines = _config.Keys
                .Where(key => Sections.Contains(key.Section))
                .Select(key => $"{key.Section}|{key.Key}={_config[key].GetSerializedValue()}")
                .ToList();
            File.WriteAllLines(PathFor(name), lines);
            _status = "Exported " + Path.GetFileName(PathFor(name));
            _nextScan = 0f;
        }
        catch (Exception e)
        {
            Fail("Export failed", e);
        }
    }

    private static void Import(string name)
    {
        try
        {
            var file = new FileInfo(PathFor(name));
            if (!file.Exists) { _status = "No preset with that name"; return; }
            if (file.Length > 64 * 1024) { _status = "File is too big to be a preset"; return; }

            string[] lines = File.ReadAllLines(file.FullName);
            Export("backup before import"); // in case the preset is broken

            Dictionary<string, ConfigEntryBase> allowed = _config.Keys
                .Where(key => Sections.Contains(key.Section))
                .ToDictionary(key => key.Section + "|" + key.Key, key => _config[key]);

            int applied = 0;
            foreach (string line in lines)
            {
                int split = line.IndexOf('=');
                if (split < 0 || !allowed.TryGetValue(line.Substring(0, split), out ConfigEntryBase entry)) continue;
                if (TryRead(line.Substring(split + 1), entry.SettingType, out object value))
                {
                    entry.BoxedValue = value; // BepInEx keeps sliders inside their limits
                    applied++;
                }
            }
            _status = $"Imported {applied} settings";
        }
        catch (Exception e)
        {
            Fail("Import failed", e);
        }
    }

    private static bool TryRead(string text, Type type, out object value)
    {
        value = null;
        try
        {
            value = TomlTypeConverter.ConvertToValue(text, type);
        }
        catch (Exception e)
        {
            _log.LogWarning($"Failed to parse {text} as {type}: {e}");
            return false;
        }
        if (value is float number) return Sensible(number);
        if (value is Vector3 vector) return Sensible(vector.x) && Sensible(vector.y) && Sensible(vector.z);
        return false;
    }

    private static bool Sensible(float number) =>
        !float.IsNaN(number) && !float.IsInfinity(number) && Mathf.Abs(number) <= 360f;

    private static void Fail(string message, Exception e)
    {
        _status = message + ", see LogOutput.log";
        _log.LogError($"{message}: {e}");
    }
}