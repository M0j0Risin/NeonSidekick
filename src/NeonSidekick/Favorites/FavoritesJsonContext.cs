using System.Text.Json.Serialization;

namespace NeonSidekick.Favorites;

/// <summary>The favorites' file (2026-11-29, <see cref="PictureFavorites"/>), source-generated for NativeAOT; nulls left out so a plain favorite stays short.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PictureFavoritesFile))]
public sealed partial class FavoritesJsonContext : JsonSerializerContext;
