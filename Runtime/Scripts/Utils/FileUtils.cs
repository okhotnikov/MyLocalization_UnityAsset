namespace MLoc.Utils
{
    using UnityEngine;
    using System.IO;

    public static class FileUtils
    {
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
            var resource = Resources.Load<TextAsset>(resourceFileName);
            var bytes = resource?.bytes;
            if (resource != null)
                Resources.UnloadAsset(resource);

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
