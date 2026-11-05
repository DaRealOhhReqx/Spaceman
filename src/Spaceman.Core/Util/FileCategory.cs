namespace Spaceman.Core.Util;

public enum FileCategory
{
    Other,
    Images,
    Video,
    Audio,
    Archives,
    Documents,
    Code,
    Programs,
}

public static class FileCategories
{
    private static readonly Dictionary<string, FileCategory> Map = Build();

    /// <summary>Returns the category for an extension, with or without the leading dot.</summary>
    public static FileCategory Of(string extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return FileCategory.Other;
        }

        var key = extension[0] == '.' ? extension[1..] : extension;
        return Map.TryGetValue(key.ToLowerInvariant(), out var category) ? category : FileCategory.Other;
    }

    private static Dictionary<string, FileCategory> Build()
    {
        var map = new Dictionary<string, FileCategory>(StringComparer.Ordinal);

        void Add(FileCategory category, string extensions)
        {
            foreach (var ext in extensions.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                map[ext] = category;
            }
        }

        Add(FileCategory.Images, "jpg jpeg png gif bmp tif tiff webp heic heif raw cr2 nef arw dng svg ico psd");
        Add(FileCategory.Video, "mp4 mkv avi mov wmv flv webm m4v mpg mpeg ts m2ts vob");
        Add(FileCategory.Audio, "mp3 flac wav aac ogg m4a wma opus aiff");
        Add(FileCategory.Archives, "zip rar 7z tar gz bz2 xz iso img vhd vhdx vmdk wim cab");
        Add(FileCategory.Documents, "pdf doc docx xls xlsx ppt pptx txt rtf odt ods csv md epub pst ost msg");
        Add(FileCategory.Code, "cs js py java cpp c h hpp json xml html css sql go rs php rb xaml");
        Add(FileCategory.Programs, "exe dll msi sys bat cmd ps1 com lib pdb obj");
        return map;
    }
}
