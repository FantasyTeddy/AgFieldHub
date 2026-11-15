namespace AgFieldHub.Storage;

/// <summary>The folder that holds all data of an installation (architecture, section 6.1).</summary>
public sealed class DataFolder(string path)
{
    public string Path { get; } = System.IO.Path.GetFullPath(path);

    public string DatabaseFile => System.IO.Path.Combine(Path, "agfieldhub.db");

    public string OriginalsFolder => System.IO.Path.Combine(Path, "originals");

    /// <summary>Creates the folder and its subfolders if they do not exist.</summary>
    public void Create()
    {
        Directory.CreateDirectory(Path);
        Directory.CreateDirectory(OriginalsFolder);
    }
}
