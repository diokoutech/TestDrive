using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Upload;

namespace TestDriveWeb.Services;

     public interface IGoogleDriveService
    {
        Task<string> UploadFileAsync(IFormFile file, string folderId = null);
        Task<List<string>> UploadMultipleFilesAsync(List<IFormFile> files, string folderId = null);
        Task<string> CreateFolderAsync(string folderName, string parentFolderId = null);
        Task<List<DriveFileDto>> ListFilesAsync(string folderId = null);
        Task<bool> DeleteFileAsync(string fileId);
        Task<Stream> DownloadFileAsync(string fileId);
    }

    public class DriveFileDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string MimeType { get; set; }
        public long? Size { get; set; }
        public DateTime? CreatedTime { get; set; }
        public string WebViewLink { get; set; }
        public string WebContentLink { get; set; }
        public string ThumbnailLink { get; set; }
    }

    public class GoogleDriveService : IGoogleDriveService
    {
        private readonly DriveService _driveService;
        private readonly IConfiguration _configuration;

        public GoogleDriveService(IConfiguration configuration)
        {
            _configuration = configuration;
            _driveService = GetDriveService();
        }

        private DriveService GetDriveService()
        {
            // Chemin vers le fichier JSON des credentials
            string credentialPath = _configuration["GoogleDrive:CredentialPath"];
            
            GoogleCredential credential;
            using (var stream = new FileStream(credentialPath, FileMode.Open, FileAccess.Read))
            {
                credential = GoogleCredential.FromStream(stream)
                    .CreateScoped(DriveService.ScopeConstants.Drive);
            }

            return new DriveService(new BaseClientService.Initializer()
            {
                HttpClientInitializer = credential,
                ApplicationName = _configuration["GoogleDrive:ApplicationName"]
            });
        }

        public async Task<string> UploadFileAsync(IFormFile file, string folderId = null)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException("Le fichier est vide ou invalide");

            var fileMetadata = new Google.Apis.Drive.v3.Data.File()
            {
                Name = file.FileName
            };

            if (!string.IsNullOrEmpty(folderId))
            {
                fileMetadata.Parents = new List<string> { folderId };
            }

            using (var stream = file.OpenReadStream())
            {
                var request = _driveService.Files.Create(
                    fileMetadata,
                    stream,
                    file.ContentType);

                request.Fields = "id, name, webViewLink";
                request.SupportsAllDrives = true;                // Indique prise en charge des Shared Drives
                var progress = await request.UploadAsync();

                if (progress.Status == UploadStatus.Failed)
                {
                    throw new Exception($"Échec de l'upload: {progress.Exception.Message}");
                }

                var uploadedFile = request.ResponseBody;
                return uploadedFile.Id;
            }
        }

        public async Task<List<string>> UploadMultipleFilesAsync(List<IFormFile> files, string folderId = null)
        {
            var uploadedFileIds = new List<string>();

            foreach (var file in files)
            {
                try
                {
                    var fileId = await UploadFileAsync(file, folderId);
                    uploadedFileIds.Add(fileId);
                }
                catch (Exception ex)
                {
                    // Logger l'erreur
                    Console.WriteLine($"Erreur upload {file.FileName}: {ex.Message}");
                }
            }

            return uploadedFileIds;
        }

        public async Task<string> CreateFolderAsync(string folderName, string parentFolderId = null)
        {
            var folderMetadata = new Google.Apis.Drive.v3.Data.File()
            {
                Name = folderName,
                MimeType = "application/vnd.google-apps.folder"
            };

            if (!string.IsNullOrEmpty(parentFolderId))
            {
                folderMetadata.Parents = new List<string> { parentFolderId };
            }

            var request = _driveService.Files.Create(folderMetadata);
            request.Fields = "id";
            var folder = await request.ExecuteAsync();

            return folder.Id;
        }

        public async Task<List<DriveFileDto>> ListFilesAsync(string folderId = null)
        {
            try
            {
                var request = _driveService.Files.List();
                request.PageSize = 100;
                request.Fields = "files(id, name, mimeType, size, createdTime, webViewLink, webContentLink, thumbnailLink)";
            
                // Filtrer par dossier si spécifié
                if (!string.IsNullOrEmpty(folderId))
                {
                    request.Q = $"'{folderId}' in parents and trashed=false";
                }
                else
                {
                    request.Q = "trashed=false";
                }
            
                request.OrderBy = "createdTime desc";

                // Support des Shared Drives (Drive d'entreprise)
                request.SupportsAllDrives = true;
                request.IncludeItemsFromAllDrives = true;

                // Si un DriveId est fourni en configuration, on cible ce drive
                var driveId = _configuration["GoogleDrive:DriveId"];
                if (!string.IsNullOrWhiteSpace(driveId))
                {
                    request.Corpora = "drive";
                    request.DriveId = driveId;
                }

                var result = await request.ExecuteAsync();
            
                return result.Files.Select(f => new DriveFileDto
                {
                    Id = f.Id,
                    Name = f.Name,
                    MimeType = f.MimeType,
                    Size = f.Size,
                    CreatedTime = f.CreatedTime,
                    WebViewLink = f.WebViewLink,
                    WebContentLink = f.WebContentLink,
                    ThumbnailLink = f.ThumbnailLink
                }).ToList();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }

        }

        public async Task<bool> DeleteFileAsync(string fileId)
        {
            try
            {
                await _driveService.Files.Delete(fileId).ExecuteAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<Stream> DownloadFileAsync(string fileId)
        {
            var request = _driveService.Files.Get(fileId);
            var stream = new MemoryStream();
            
            await request.DownloadAsync(stream);
            stream.Position = 0;
            
            return stream;
        }
    }

