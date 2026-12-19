using System;
using System.IO;

namespace UmiAchievementClaimer
{
    internal static class UserPreferences
    {
        internal static string Folder
        {
            get
            {
                return AppDomain.CurrentDomain.GetData("UmiAchievementClaimer.TestPreferences") as string ??
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UmiAchievementClaimer");
            }
        }
        // The two short settings remain independent of Steam accounts and library history.
        internal static bool Read(string name, bool fallback)
        {
            try
            {
                bool saved;
                string file = Path.Combine(Folder, name + ".cfg");
                return File.Exists(file) && bool.TryParse(File.ReadAllText(file), out saved) ? saved : fallback;
            }
            catch (IOException) { return fallback; }
            catch (UnauthorizedAccessException) { return fallback; }
        }
        internal static void Save(string name, bool value)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Path.Combine(Folder, name + ".cfg"), value.ToString());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
