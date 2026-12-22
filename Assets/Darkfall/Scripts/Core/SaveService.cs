using System;
using UnityEngine;

namespace Darkfall.Core
{
    public static class SaveService
    {
        private const string Key = "darkfall.save.v1";

        // Batch previews and the executable smoke run can be interrupted at any frame.
        // Never allow these modes to persist a test score or default settings to the real profile.
        private static readonly bool Preview = IsPreview();
        private static string previewData;

        private static bool IsPreview()
        {
            foreach (var arg in Environment.GetCommandLineArgs())
                if (arg == "-darkfall-smoke" || arg == "-darkfall-lighting-audit" ||
                    arg == "-darkfall-ui-matrix") return true;
            return false;
        }

        public static SaveData Load()
        {
            var raw = CaptureRaw();
            if (string.IsNullOrEmpty(raw)) return new SaveData();
            try
            {
                return JsonUtility.FromJson<SaveData>(raw) ?? new SaveData();
            }
            catch
            {
                return new SaveData();
            }
        }

        public static void Save(SaveData data)
        {
            RestoreRaw(JsonUtility.ToJson(data));
        }

        /// <summary>
        /// Captures the exact persisted representation, including the distinction between an
        /// absent save and a default save. Release smoke tests use this to remain non-destructive.
        /// </summary>
        public static string CaptureRaw() => Preview ? previewData :
            PlayerPrefs.HasKey(Key) ? PlayerPrefs.GetString(Key) : null;

        public static void RestoreRaw(string snapshot)
        {
            if (Preview) { previewData = snapshot; return; }
            if (snapshot == null) PlayerPrefs.DeleteKey(Key);
            else PlayerPrefs.SetString(Key, snapshot);
            PlayerPrefs.Save();
        }
    }
}
