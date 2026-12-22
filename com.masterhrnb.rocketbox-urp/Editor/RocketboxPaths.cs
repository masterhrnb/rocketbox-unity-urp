using System.IO;
using UnityEngine;

namespace RocketboxUrp.Editor
{
    /// <summary>
    /// Where the prepared Rocketbox files live. Default: Assets/Rocketbox.
    /// To change it, create ProjectSettings/RocketboxUrpSettings.json: { "root": "Assets/ThirdParty/Rocketbox" }
    /// </summary>
    public static class RocketboxPaths
    {
        public const string DefaultRoot = "Assets/Rocketbox";
        const string SettingsFile = "ProjectSettings/RocketboxUrpSettings.json";

        [System.Serializable]
        class Settings
        {
            public string root;
        }

        static string root;

        /// <summary>Root folder without a trailing slash (e.g. "Assets/Rocketbox").</summary>
        public static string Root
        {
            get
            {
                if (root != null) return root;
                string r = DefaultRoot;
                if (File.Exists(SettingsFile))
                {
                    var s = JsonUtility.FromJson<Settings>(File.ReadAllText(SettingsFile));
                    if (s != null && !string.IsNullOrWhiteSpace(s.root)) r = s.root.Trim().Replace('\\', '/').TrimEnd('/');
                }
                root = r;
                return root;
            }
        }

        public static string MaterialDir => Root + "/Materials";
        public static string PalettePath => MaterialDir + "/TintPalette.png";
        public static string CatalogPath => Root + "/Resources/" + PeopleCatalog.ResourcePath + ".asset";

        /// <summary>Whether an asset path is inside the root.</summary>
        public static bool Contains(string assetPath) => assetPath.StartsWith(Root + "/");
    }
}
