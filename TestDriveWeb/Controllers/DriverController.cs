using Microsoft.AspNetCore.Mvc;
using TestDriveWeb.Services;

namespace TestDriveWeb.Controllers;


[ApiController]
[Route("api/[controller]")]
public class DriverController : ControllerBase
{
    private readonly IGoogleDriveService _googleDriveService;
    private readonly IConfiguration _configuration;

    public DriverController(IGoogleDriveService googleDriveService, IConfiguration configuration)
    {
        _googleDriveService = googleDriveService;
        _configuration = configuration;
    }

    /// <summary>
    /// Récupère la liste des fichiers Google Drive
    /// </summary>
    [HttpGet("list")] // 👉 GET api/driver/list
    public async Task<IActionResult> GetListFiles()
    {
        try
        {
            string folderId = _configuration["GoogleDrive:FolderId"];
            var files = await _googleDriveService.ListFilesAsync(folderId);
            return Ok(files);
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Erreur : {ex.Message}");
        }
    }

    /// <summary>
    /// Upload d’un fichier unique
    /// </summary>
    [HttpPost("upload")] // 👉 POST api/driver/upload
    public async Task<IActionResult> UploadFile(IFormFile file)
    {
        try
        {
            if (file == null || file.Length == 0)
                return BadRequest("Veuillez sélectionner un fichier.");
            string folderId = _configuration["GoogleDrive:FolderId"];
            var fileId = await _googleDriveService.UploadFileAsync(file, folderId);
            return Ok(new { message = "Fichier uploadé avec succès", fileId });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Erreur : {ex.Message}");
        }
    }

    /// <summary>
    /// Upload de plusieurs fichiers
    /// </summary>
    [HttpPost("upload/multiple")] // 👉 POST api/driver/upload/multiple
    public async Task<IActionResult> UploadMultipleFiles(List<IFormFile> files)
    {
        try
        {
            if (files == null || !files.Any())
                return BadRequest("Veuillez sélectionner au moins un fichier.");

            string folderId = _configuration["GoogleDrive:FolderId"];
            var fileIds = await _googleDriveService.UploadMultipleFilesAsync(files, folderId);

            return Ok(new { message = $"{fileIds.Count} fichier(s) uploadé(s)", fileIds });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Erreur : {ex.Message}");
        }
    }

    /// <summary>
    /// Supprime un fichier Google Drive
    /// </summary>
    [HttpDelete("delete/{fileId}")] // 👉 DELETE api/driver/delete/1A2B3C4D
    public async Task<IActionResult> DeleteFile(string fileId)
    {
        try
        {
            var result = await _googleDriveService.DeleteFileAsync(fileId);
            if (!result)
                return NotFound("Fichier introuvable ou non supprimé.");

            return Ok(new { message = "Fichier supprimé avec succès" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Erreur : {ex.Message}");
        }
    }

    /// <summary>
    /// Télécharge un fichier Google Drive
    /// </summary>
    [HttpGet("download/{fileId}")] // 👉 GET api/driver/download/1A2B3C4D
    public async Task<IActionResult> DownloadFile(string fileId, [FromQuery] string fileName)
    {
        try
        {
            var stream = await _googleDriveService.DownloadFileAsync(fileId);
            return File(stream, "application/octet-stream", fileName);
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Erreur : {ex.Message}");
        }
    }
}
