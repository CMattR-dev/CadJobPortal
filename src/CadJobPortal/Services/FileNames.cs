namespace CadJobPortal.Services;

public static class FileNames
{
    // Windows' invalid file-name characters, used on every OS so behavior is the same everywhere
    private const string Invalid = "<>:\"/\\|?*";
    public const int MaxLength = 120;

    /// <summary>
    /// Makes an uploaded file name safe to store: strips any folder part (either slash style),
    /// control and illegal characters, trailing dots, and overly long names.
    /// </summary>
    public static string Sanitize(string? raw)
    {
        string name = raw ?? "";
        int lastSlash = name.LastIndexOfAny(new[] { '/', '\\' });
        if (lastSlash >= 0) name = name[(lastSlash + 1)..];

        name = new string(name.Where(c => !char.IsControl(c) && !Invalid.Contains(c)).ToArray()).Trim().TrimEnd('.');
        if (name.Length == 0) name = "upload";

        if (name.Length > MaxLength)
        {
            string ext = Path.GetExtension(name);
            if (ext.Length >= MaxLength) ext = "";
            name = name[..(MaxLength - ext.Length)] + ext;
        }
        return name;
    }
}
