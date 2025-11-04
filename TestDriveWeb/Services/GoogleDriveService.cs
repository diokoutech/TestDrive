using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Upload;
using Google;
using System.Net;
using TestDriveWeb.Services.Dtos;

namespace TestDriveWeb.Services;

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

            // Déterminer le parent: d'abord le folderId fourni, sinon celui de la config,
            // sinon le DriveId (racine du Shared Drive). Évite 'My Drive' du service account (pas de quota).
            var configFolderId = _configuration["GoogleDrive:FolderId"];
            var driveId = _configuration["GoogleDrive:DriveId"];
            var parentId = !string.IsNullOrWhiteSpace(folderId)
                ? folderId
                : (!string.IsNullOrWhiteSpace(configFolderId) ? configFolderId : driveId);

            if (!string.IsNullOrWhiteSpace(parentId))
            {
                fileMetadata.Parents = new List<string> { parentId };
            }
            else
            {
                throw new InvalidOperationException("Aucun dossier cible ni DriveId configuré. Configurez 'GoogleDrive:FolderId' ou 'GoogleDrive:DriveId'.");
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
                    if (progress.Exception is GoogleApiException gex && gex.HttpStatusCode == HttpStatusCode.Forbidden &&
                        (gex.Message?.Contains("Service Accounts do not have storage quota", StringComparison.OrdinalIgnoreCase) ?? false))
                    {
                        throw new Exception("Échec de l'upload (403): le compte de service n'a pas de quota. Uploadez vers un Shared Drive (configurez 'GoogleDrive:DriveId' et partagez le Drive avec le compte de service).", gex);
                    }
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
            else
            {
                // Si aucun parent fourni, cibler la racine du Shared Drive si DriveId est défini
                var driveId = _configuration["GoogleDrive:DriveId"];
                if (!string.IsNullOrWhiteSpace(driveId))
                {
                    folderMetadata.Parents = new List<string> { driveId };
                }
            }

            var request = _driveService.Files.Create(folderMetadata);
            request.Fields = "id";
            request.SupportsAllDrives = true;  // Support des Shared Drives
            var folder = await request.ExecuteAsync();

            return folder.Id;
        }

        public async Task<List<DriveFileDto>> ListFilesAsync(string folderId = null)
        {
            try
            {
                // drives dispo
                var drivesRequest = _driveService.Drives.List();
                drivesRequest.PageSize = 10; // nombre de shared drives à récupérer
                var drives = await drivesRequest.ExecuteAsync();
                foreach (var drive in drives.Drives)
                {
                    Console.WriteLine($"Nom du Shared Drive : {drive.Name}, ID : {drive.Id}");
                }
                // 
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
            catch (GoogleApiException gex)
            {
                var code = gex.HttpStatusCode;
                var message = code == HttpStatusCode.Forbidden ? "Accès interdit (403) au listing des fichiers. Vérifiez les droits du compte de service sur le dossier/Drive." :
                              code == HttpStatusCode.NotFound ? "Ressource introuvable (404). Le dossier n'existe pas ou n'est pas accessible." : gex.Message;
                throw new Exception(message, gex);
            }
            catch (Exception e)
            {
                throw new Exception($"Erreur lors du listing des fichiers: {e.Message}", e);
            }

        }

        public async Task<bool> DeleteFileAsync(string fileId)
        {
            try
            {
                var request = _driveService.Files.Delete(fileId);
                request.SupportsAllDrives = true;  // Support des Shared Drives
                await request.ExecuteAsync();
                return true;
            }
            catch (GoogleApiException gex) when (gex.HttpStatusCode == HttpStatusCode.Forbidden)
            {
                Console.WriteLine("Suppression interdite (403): vérifier les droits d'écriture sur le dossier/Drive.");
                return false;
            }
            catch (GoogleApiException gex) when (gex.HttpStatusCode == HttpStatusCode.NotFound)
            {
                Console.WriteLine("Fichier introuvable (404) ou inaccessible.");
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur suppression: {ex.Message}");
                return false;
            }
        }

        public async Task<Stream> DownloadFileAsync(string fileId)
        {
            var request = _driveService.Files.Get(fileId);
            request.SupportsAllDrives = true;
            var stream = new MemoryStream();
            
            await request.DownloadAsync(stream);
            stream.Position = 0;
            
            return stream;
        }

        public async Task<bool> FolderExistsAsync(string folderId)
        {
            if (string.IsNullOrEmpty(folderId))
                return false;

            try
            {
                var request = _driveService.Files.Get(folderId);
                request.Fields = "id, mimeType, trashed";
                request.SupportsAllDrives = true;
                
                var file = await request.ExecuteAsync();
                
                // Vérifier que c'est bien un dossier et qu'il n'est pas dans la corbeille
                return file.MimeType == "application/vnd.google-apps.folder" && 
                       (file.Trashed == null || file.Trashed == false);
            }
            catch (GoogleApiException gex) when (gex.HttpStatusCode == HttpStatusCode.Forbidden || gex.HttpStatusCode == HttpStatusCode.NotFound)
            {
                // Le dossier n'existe pas ou n'est pas accessible
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async Task<FolderPermissions> CheckFolderPermissionsAsync(string folderId)
        {
            var permissions = new FolderPermissions();

            if (string.IsNullOrEmpty(folderId))
            {
                permissions.ErrorMessage = "FolderId est vide";
                return permissions;
            }

            // Vérifier les droits de lecture en essayant de lister les fichiers
            try
            {
                var request = _driveService.Files.List();
                request.Q = $"'{folderId}' in parents and trashed=false";
                request.PageSize = 1;
                request.Fields = "files(id)";
                request.SupportsAllDrives = true;
                request.IncludeItemsFromAllDrives = true;
                
                await request.ExecuteAsync();
                permissions.CanRead = true;
            }
            catch (GoogleApiException gex)
            {
                permissions.CanRead = false;
                var code = gex.HttpStatusCode;
                if (code == HttpStatusCode.Forbidden)
                {
                    permissions.ErrorMessage = "Lecture interdite (403): partagez le dossier/Drive avec le compte de service.";
                }
                else if (code == HttpStatusCode.NotFound)
                {
                    permissions.ErrorMessage = "Dossier introuvable (404) ou non accessible.";
                }
                else
                {
                    permissions.ErrorMessage = $"Pas de droit de lecture: {gex.Message}";
                }
            }
            catch (Exception ex)
            {
                permissions.CanRead = false;
                permissions.ErrorMessage = $"Pas de droit de lecture: {ex.Message}";    
            }

            // Vérifier les droits d'écriture en créant un fichier test temporaire
            try
            {
                var testFileName = $".test_write_permission_{Guid.NewGuid()}.txt";
                var testFileMetadata = new Google.Apis.Drive.v3.Data.File()
                {
                    Name = testFileName,
                    Parents = new List<string> { folderId }
                };

                using (var testStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("test")))
                {
                    var createRequest = _driveService.Files.Create(testFileMetadata, testStream, "text/plain");
                    createRequest.Fields = "id";
                    createRequest.SupportsAllDrives = true;
                    
                    var testFile = await createRequest.UploadAsync();
                    
                    if (testFile.Status == UploadStatus.Completed && createRequest.ResponseBody != null)
                    {
                        permissions.CanWrite = true;
                        
                        // Supprimer le fichier test
                        try
                        {
                            await _driveService.Files.Delete(createRequest.ResponseBody.Id).ExecuteAsync();
                        }
                        catch
                        {
                            // Ignorer les erreurs de suppression du fichier test
                        }
                    }
                    else
                    {
                        permissions.CanWrite = false;
                        if (string.IsNullOrEmpty(permissions.ErrorMessage))
                        {
                            permissions.ErrorMessage = "Impossible de créer un fichier test";
                        }
                    }
                }
            }
            catch (GoogleApiException gex)
            {
                permissions.CanWrite = false;
                if (string.IsNullOrEmpty(permissions.ErrorMessage))
                {
                    if (gex.HttpStatusCode == HttpStatusCode.Forbidden)
                    {
                        permissions.ErrorMessage = "Écriture interdite (403): accorder le rôle Éditeur/Contributeur au compte de service.";
                    }
                    else if (gex.HttpStatusCode == HttpStatusCode.NotFound)
                    {
                        permissions.ErrorMessage = "Dossier introuvable (404) pour l'écriture.";
                    }
                    else
                    {
                        permissions.ErrorMessage = $"Pas de droit d'écriture: {gex.Message}";
                    }
                }
            }
            catch (Exception ex)
            {
                permissions.CanWrite = false;
                if (string.IsNullOrEmpty(permissions.ErrorMessage))
                {
                    permissions.ErrorMessage = $"Pas de droit d'écriture: {ex.Message}";
                }
            }

            return permissions;
        }

        public async Task<string> EnsureFolderExistsAsync(string folderId, string folderName = null)
        {
            if (string.IsNullOrEmpty(folderId))
                throw new ArgumentException("FolderId ne peut pas être vide");

            // Vérifier si le dossier existe
            var exists = await FolderExistsAsync(folderId);
            
            if (exists)
            {
                // Vérifier les permissions
                var permissions = await CheckFolderPermissionsAsync(folderId);
                
                if (!permissions.CanRead)
                {
                    throw new UnauthorizedAccessException($"Pas de droit de lecture sur le dossier '{folderId}'. {permissions.ErrorMessage}");
                }
                
                if (!permissions.CanWrite)
                {
                    throw new UnauthorizedAccessException($"Pas de droit d'écriture sur le dossier '{folderId}'. {permissions.ErrorMessage}");
                }
                
                return folderId;
            }

            // Le dossier n'existe pas, le créer
            if (string.IsNullOrEmpty(folderName))
            {
                folderName = $"Dossier_{DateTime.Now:yyyyMMdd_HHmmss}";
            }

            var createdFolderId = await CreateFolderAsync(folderName);
            
            return createdFolderId;
        }
    }

