using TestDriveWeb.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddControllers();
builder.Services.AddScoped<IGoogleDriveService, GoogleDriveService>();
var app = builder.Build();

// Vérifier et créer le dossier Google Drive si nécessaire (optionnel)
var checkOnStartup = app.Configuration.GetValue<bool>("GoogleDrive:CheckOnStartup");
if (checkOnStartup)
{
    await EnsureGoogleDriveFolderAsync(app.Services, app.Configuration);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

// Fonction pour vérifier et créer le dossier Google Drive
static async Task EnsureGoogleDriveFolderAsync(IServiceProvider services, IConfiguration configuration)
{
    var folderId = configuration["GoogleDrive:FolderId"];
    var folderName = configuration["GoogleDrive:FolderName"];

    if (string.IsNullOrEmpty(folderId))
    {
        Console.WriteLine("Avertissement: Aucun FolderId configuré dans appsettings.json");
        return;
    }

    using var scope = services.CreateScope();
    var driveService = scope.ServiceProvider.GetRequiredService<IGoogleDriveService>();
    
    try
    {
        var finalFolderId = await driveService.EnsureFolderExistsAsync(folderId, string.IsNullOrWhiteSpace(folderName) ? null : folderName);
        
        if (finalFolderId != folderId)
        {
            Console.WriteLine($"Le dossier avec l'ID '{folderId}' n'existait pas. Un nouveau dossier a été créé avec l'ID: '{finalFolderId}'");
            Console.WriteLine($"Veuillez mettre à jour le FolderId dans appsettings.json avec la nouvelle valeur: {finalFolderId}");
        }
        else
        {
            // Vérifier les permissions
            var permissions = await driveService.CheckFolderPermissionsAsync(folderId);
            
            if (permissions.CanRead && permissions.CanWrite)
            {
                Console.WriteLine($"✓ Le dossier Google Drive avec l'ID '{folderId}' existe et est accessible avec tous les droits (lecture/écriture).");
            }
            else
            {
                Console.WriteLine($"⚠ Le dossier Google Drive avec l'ID '{folderId}' existe mais les permissions sont limitées:");
                Console.WriteLine($"  - Lecture: {(permissions.CanRead ? "✓" : "✗")}");
                Console.WriteLine($"  - Écriture: {(permissions.CanWrite ? "✓" : "✗")}");
                if (!string.IsNullOrEmpty(permissions.ErrorMessage))
                {
                    Console.WriteLine($"  Erreur: {permissions.ErrorMessage}");
                }
            }
        }
    }
    catch (UnauthorizedAccessException ex)
    {
        Console.WriteLine($"❌ Erreur de permissions sur le dossier Google Drive: {ex.Message}");
        Console.WriteLine("Veuillez vérifier les permissions du compte de service sur ce dossier.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"❌ Erreur lors de la vérification du dossier Google Drive: {ex.Message}");
    }
}
