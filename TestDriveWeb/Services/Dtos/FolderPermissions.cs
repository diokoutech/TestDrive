namespace TestDriveWeb.Services.Dtos;

public class FolderPermissions
{
    public bool CanRead { get; set; }
    public bool CanWrite { get; set; }
    public string ErrorMessage { get; set; }
}
