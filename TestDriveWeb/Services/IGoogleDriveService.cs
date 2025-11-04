using TestDriveWeb.Services.Dtos;

namespace TestDriveWeb.Services;

public interface IGoogleDriveService
{
    Task<string> UploadFileAsync(IFormFile file, string folderId = null);
    Task<List<string>> UploadMultipleFilesAsync(List<IFormFile> files, string folderId = null);
    Task<string> CreateFolderAsync(string folderName, string parentFolderId = null);
    Task<List<DriveFileDto>> ListFilesAsync(string folderId = null);
    Task<bool> DeleteFileAsync(string fileId);
    Task<Stream> DownloadFileAsync(string fileId);
    Task<bool> FolderExistsAsync(string folderId);
    Task<string> EnsureFolderExistsAsync(string folderId, string folderName = null);
    Task<FolderPermissions> CheckFolderPermissionsAsync(string folderId);
}
