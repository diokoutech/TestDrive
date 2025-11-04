namespace TestDriveWeb.Services.Dtos;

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
