using System.Text.Json;
using System.Text.Json.Serialization;
using Osmium.Core.Models;

namespace Osmium.Core.Services;

public sealed record CloudTouchLayout(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("buttons")] JsonElement Buttons,
    [property: JsonPropertyName("builtIn")] bool BuiltIn);

public sealed record CloudTouchLayouts(
    [property: JsonPropertyName("revision")] long Revision,
    [property: JsonPropertyName("presets")] CloudTouchLayout[] Presets,
    [property: JsonPropertyName("next_cursor")] string? Next);

public sealed record SharedTouchLayout(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("game")] string? Game,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("uses")] int Uses,
    [property: JsonPropertyName("shares")] int Shares,
    [property: JsonPropertyName("layout")] CloudTouchLayout? Layout)
{
    [JsonPropertyName("status")]
    public string? Status { get; init; }
}

public sealed record TouchLayoutGame(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name);

public sealed record TouchLayoutFeed<T>(
    [property: JsonPropertyName("items")] T[] Items,
    [property: JsonPropertyName("next")] string? Next);

public sealed partial class AccountService
{
    private const string TouchLayoutsPath = "/api/account/touch-layouts";
    private const string LayoutExchangePath = "/api/account/layout-exchange";

    private static string LayoutQuery(string path, params (string Key, string? Value)[] values) =>
        path + "?" + string.Join("&", values.Where(pair => !string.IsNullOrEmpty(pair.Value))
            .Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value!)}"));

    public Task<AccountApiResult<CloudTouchLayouts>> GetTouchLayoutsAsync(string? cursor) =>
        SendAuthenticatedJsonAsync<CloudTouchLayouts>(HttpMethod.Get,
            LayoutQuery(TouchLayoutsPath, ("version", "2"), ("cursor", cursor)));

    public Task<AccountApiResult<object>> ChangeTouchLayoutAsync(long revision, CloudTouchLayout? layout, string? removed) =>
        SendAuthenticatedJsonAsync<object>(HttpMethod.Post, TouchLayoutsPath, new
        {
            revision,
            upserts = layout != null ? new[] { layout } : [],
            removes = removed != null ? new[] { removed } : []
        });

    public Task<AccountApiResult<TouchLayoutFeed<SharedTouchLayout>>> GetLayoutExchangeAsync(
        string view, string? cursor, string? search, string? game) =>
        SendAuthenticatedJsonAsync<TouchLayoutFeed<SharedTouchLayout>>(HttpMethod.Get,
            LayoutQuery(LayoutExchangePath, ("view", view), ("cursor", cursor), ("q", search), ("game", game)));

    public Task<AccountApiResult<SharedTouchLayout>> GetSharedTouchLayoutAsync(string view, string id) =>
        SendAuthenticatedJsonAsync<SharedTouchLayout>(HttpMethod.Get,
            LayoutQuery(LayoutExchangePath, ("view", view), ("id", id)));

    public Task<AccountApiResult<TouchLayoutFeed<TouchLayoutGame>>> GetTouchLayoutGamesAsync(string? cursor, string search) =>
        SendAuthenticatedJsonAsync<TouchLayoutFeed<TouchLayoutGame>>(HttpMethod.Get,
            LayoutQuery(LayoutExchangePath, ("view", "games"), ("cursor", cursor), ("q", search)));

    public Task<AccountApiResult<object>> ImportTouchLayoutAsync(string view, string id) =>
        SendAuthenticatedJsonAsync<object>(HttpMethod.Post, LayoutExchangePath + "/import", new { view, id });

    public Task<AccountApiResult<object>> DeletePublishedTouchLayoutAsync(string id) =>
        SendAuthenticatedJsonAsync<object>(HttpMethod.Post, LayoutExchangePath + "/delete", new { id });
}
