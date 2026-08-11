namespace MLoc.Utils
{
    using UnityEngine;
    using System.IO;

    public static class FileUtils
    {
        public static string LoadResourceAsString(string resourceFileName, string filePath)
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                return Resources.Load<TextAsset>(resourceFileName)?.text;

            return File.Exists(filePath) ? File.ReadAllText(filePath) : null;
#else
            return Resources.Load<TextAsset>(resourceFileName)?.text;
#endif
        }

        public static byte[] LoadResourceAsBytes(string resourceFileName, string filePath)
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                return LoadResourceBytes(resourceFileName);

            var dictionaryBytes = File.Exists(filePath) ? File.ReadAllBytes(filePath) : null;
#else
            var dictionaryBytes = Resources.Load<TextAsset>(resourceFileName)?.bytes;
#endif

            if (dictionaryBytes != null)
                return dictionaryBytes;

            Debug.LogWarning($"{resourceFileName} not found or empty.");
            return null;
        }

        private static byte[] LoadResourceBytes(string resourceFileName)
        {
            var bytes = Resources.Load<TextAsset>(resourceFileName)?.bytes;
            if (bytes == null)
                Debug.LogWarning($"{resourceFileName} not found or empty.");

            return bytes;
        }

        public static void EnsureDirectoryExists(string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
    }
}
