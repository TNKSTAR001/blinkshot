#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// Declares the one permission the game uses. Unity adds it only when code calls Handheld.Vibrate, and this game talks to Android's vibrator itself.
    /// </summary>
    sealed class VibratePermission : IPostGenerateGradleAndroidProject
    {
        const string AndroidNames = "http://schemas.android.com/apk/res/android", Element = "uses-permission", Permission = "android.permission.VIBRATE";
        public int callbackOrder => 0;

        /// <param name="path">The unityLibrary module of the generated Gradle project.</param>
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file = Path.Combine(path, "src", "main", "AndroidManifest.xml"); var document = new XmlDocument(); document.Load(file); XmlElement root = document.DocumentElement;
            foreach (XmlNode n in root.GetElementsByTagName(Element)) if (((XmlElement)n).GetAttribute("name", AndroidNames) == Permission) return;
            XmlElement permission = document.CreateElement(Element); permission.SetAttribute("name", AndroidNames, Permission); root.PrependChild(permission); document.Save(file);
        }
    }
}
#endif
