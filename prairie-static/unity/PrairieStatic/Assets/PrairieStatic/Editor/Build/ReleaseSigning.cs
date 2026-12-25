using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;

namespace PrairieStatic.Editor
{
    /// <summary>
    /// The upload key for the length of one build. It comes from environment variables only; the player settings are put back afterwards, so
    /// neither the path nor a password can end up in a file of the project or in the log.
    /// </summary>
    sealed class ReleaseSigning : IDisposable
    {
        const string KeystorePath = "PS_KEYSTORE_PATH", KeystorePassword = "PS_KEYSTORE_PASSWORD", KeyAlias = "PS_KEY_ALIAS", KeyPassword = "PS_KEY_PASSWORD";

        readonly bool _custom = PlayerSettings.Android.useCustomKeystore; readonly string _store = PlayerSettings.Android.keystoreName, _alias = PlayerSettings.Android.keyaliasName;

        public static ReleaseSigning FromEnvironment()
        {
            var missing = new List<string>(); string Read(string name) { string v = Environment.GetEnvironmentVariable(name); if (string.IsNullOrEmpty(v)) missing.Add(name); return v; }
            string store = Read(KeystorePath), storePassword = Read(KeystorePassword), alias = Read(KeyAlias), keyPassword = Read(KeyPassword);
            if (missing.Count > 0) throw new BuildFailedException("A release build has to be signed. Set these environment variables and start the editor from the same shell: " + string.Join(", ", missing) + ". See docs/BUILDING.md.");
            store = Path.GetFullPath(store); if (!File.Exists(store)) throw new BuildFailedException("There is no file where " + KeystorePath + " points.");
            if (store.StartsWith(Directory.GetCurrentDirectory() + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new BuildFailedException("The key is inside the project folder, where it can be committed by mistake. Move it elsewhere and change " + KeystorePath + ".");
            return new ReleaseSigning(store, storePassword, alias, keyPassword);
        }

        ReleaseSigning(string store, string storePassword, string alias, string keyPassword)
        {
            PlayerSettings.Android.useCustomKeystore = true; PlayerSettings.Android.keystoreName = store; PlayerSettings.Android.keystorePass = storePassword;
            PlayerSettings.Android.keyaliasName = alias; PlayerSettings.Android.keyaliasPass = keyPassword;
        }

        public void Dispose()
        {
            PlayerSettings.Android.useCustomKeystore = _custom; PlayerSettings.Android.keystoreName = _store; PlayerSettings.Android.keyaliasName = _alias;
            PlayerSettings.Android.keystorePass = ""; PlayerSettings.Android.keyaliasPass = ""; AssetDatabase.SaveAssets();
        }
    }
}
