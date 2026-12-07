using System.IO;

namespace Noir;

/// <summary>
/// Incognito: while it is on, watching on this PC leaves nothing behind. The player saves no place, adds nothing to
/// history, marks nothing watched and sends nothing to a phone, a TV or a history service. What you do on purpose
/// (mark watched, log, rate, add to a list) still works.
///
/// The switch belongs to the PC, not to a profile: it is one small file beside the profile list, so switching profile
/// or restarting can't quietly start recording again. It stays on until it is turned off.
/// </summary>
public static class IncognitoMode
{
    static string PathIn(string dataDirectory) => Path.Combine(MobileProfiles.Root(dataDirectory), "incognito.on");

    public static bool Load(string dataDirectory) => File.Exists(PathIn(dataDirectory));

    /// <summary>Throws when the choice can't be stored: turning it on must never only look like it worked.</summary>
    public static void Save(string dataDirectory, bool on)
    {
        var file = PathIn(dataDirectory);
        if (on)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "");
        }
        else
            File.Delete(file);
    }
}
