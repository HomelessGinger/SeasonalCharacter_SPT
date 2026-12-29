using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Services.Image;

namespace SeasonalCharacter.Server;

/// <summary>Finds the pictures that season files name.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonPictures(SeasonData data, ImageRouter images, ImageRouterService imageRoutes, ISptLogger<SeasonFiles> logger)
{
    private const string UrlBase = "/files/seasonal-perks/";

    /// <summary>Whether SPT has the picture at this address.</summary>
    public bool IsInSpt(string url) => imageRoutes.ExistsByKey(Path.ChangeExtension(url, null).ToLowerInvariant());

    /// <summary>A picture from seasons/images wins, then one SPT already has. Anything else falls back, since a missing one would show as an empty box.</summary>
    /// <param name="id">Of the modifier or season it's for, which gives the picture its address.</param>
    public string Find(string? file, string? url, string id)
    {
        var name = Path.GetFileName(file ?? url);
        if (name is not null)
        {
            var path = Path.Combine(ModFolder.Images, name);
            if (File.Exists(path))
            {
                images.AddRoute($"{UrlBase}{id}", Path.GetFullPath(path));
                return $"{UrlBase}{id}.png";
            }
        }
        if (url is not null && IsInSpt(url)) return url;
        if (name is not null) logger.Warning($"[Seasonal Character] picture not found: seasons/images/{name}");
        return data.FallbackImage;
    }
}
