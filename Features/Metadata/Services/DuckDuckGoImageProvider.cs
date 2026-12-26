using System.Text.RegularExpressions;
using System.Web;
using BookHeaven.Core.Shared;
using BookHeaven.Server.Features.Metadata.Abstractions;
using BookHeaven.Server.Features.Metadata.DTOs;

namespace BookHeaven.Server.Features.Metadata.Services;

public sealed partial class DuckDuckGoImageProvider(ILogger<DuckDuckGoImageProvider> logger) : IImageProvider
{
    private const string BASE_URL = "https://duckduckgo.com/";
    private const string USER_AGENT = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string REFERRER = "https://duckduckgo.com/";
    private const string ACCEPT = "application/json, text/javascript";
    
    private static readonly List<string> PreferredSources =
    [
        "goodreads.com",
        "amazon.com"
    ];
    
    private static readonly List<string> ParametersParts =
    [
        "size:Large",
        "layout:Tall"
    ];
    
    private static readonly List<(double width, double height)> Ratios =
    [
        (1, 1.4),
        (1, 1.5),
        (1, 1.6)
    ];
    
    private static readonly List<string> PreferredFileTypes =
    [
        ".jpg",
        ".jpeg"
    ];
    
    private static readonly string Sources = HttpUtility.UrlEncode("(" + string.Join(" OR ", PreferredSources.Select(s => $"site:{s}")) + ")");
    private static readonly string Parameters = "&iar=images&iaf=" + HttpUtility.UrlEncode(string.Join(",", ParametersParts));
    
    [GeneratedRegex(@"vqd=([-\d]+)")]
    private static partial Regex TokenRegex();
    
    private static readonly HttpClientHandler HttpClientHandler = new() { AllowAutoRedirect = true, UseCookies = true, CookieContainer = new() };
    private static readonly HttpClient HttpClient = CreateHttpClient();
    
    public async Task<Result<List<string>>> GetCoversAsync(MetadataRequest request, CancellationToken cancellationToken = default)
    {
        var query = HttpUtility.UrlEncode(request.Title + (string.IsNullOrWhiteSpace(request.Author) ? string.Empty : $" {request.Author}") + " book");
        
        try
        {
            var results = await Task.WhenAll(
                FetchCoversAsync(query, ignorePreferredSources: false, cancellationToken),
                FetchCoversAsync(query, ignorePreferredSources: true, cancellationToken));
            
            return results.SelectMany(r => r).Distinct().ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "DuckDuckGo: Error fetching covers");
            return new Error(ex.Message);
        }
    }
    
    private async Task<List<string>> FetchCoversAsync(string query, bool ignorePreferredSources, CancellationToken cancellationToken)
    {
        var token = await GetVqdTokenAsync(query, cancellationToken, ignorePreferredSources);
        return await FetchImageUrlsAsync(query, token, cancellationToken, ignorePreferredSources);
    }
    
    private async Task<string> GetVqdTokenAsync(string query, CancellationToken cancellationToken, bool ignorePreferredSources = false)
    {
        var searchUrl = $"{BASE_URL}/?t=h_&q={query}{(ignorePreferredSources ? "" : $"+{Sources}")}{Parameters}";
        var searchResponse = await MakeRequestAsync(searchUrl, cancellationToken);
        
        var tokenMatch = TokenRegex().Match(searchResponse);
        return !tokenMatch.Success ? throw new InvalidOperationException("Unable to find vqd token in DuckDuckGo response") : tokenMatch.Groups[1].Value;
    }
    
    private async Task<List<string>> FetchImageUrlsAsync(string query, string token, CancellationToken cancellationToken, bool ignorePreferredSources = false)
    {
        var apiUrl = $"{BASE_URL}i.js?o=json&q={query}{(ignorePreferredSources ? "" : $"+{Sources}")}{Parameters}&vqd={token}";
        var apiResponse = await MakeRequestAsync(apiUrl, cancellationToken, true);
        
        var imageUrls = new List<string>();
        try
        {
            var jsonDoc = System.Text.Json.JsonDocument.Parse(apiResponse);
            if (jsonDoc.RootElement.TryGetProperty("results", out var results))
            {
                foreach (var result in results.EnumerateArray())
                {
                    
                    var imageUrl = result.TryGetProperty("image", out var imageElement) ? imageElement.GetString() : string.Empty;
                    if(string.IsNullOrWhiteSpace(imageUrl) || !PreferredFileTypes.Any(t => imageUrl.EndsWith(t))) continue;
                    
                    var width = result.TryGetProperty("width", out var widthElement) ? widthElement.GetInt32() : 0;
                    var height = result.TryGetProperty("height", out var heightElement) ? heightElement.GetInt32() : 0;
                    
                    // Ignore images if ratio is not close to preferred ratios or width is too small
                    if (width < 350 || !Ratios.Any(r => Math.Abs((double)width / height - r.width / r.height) < 0.05))
                        continue;
                    
                    imageUrls.Add(imageUrl);
                }
            }
            else if(jsonDoc.RootElement.TryGetProperty("response_type", out var responseType) && responseType.GetString() == "botnet_challenge")
            {
                logger.LogWarning("DuckDuckGo: Botnet challenge detected.");
                throw new InvalidOperationException("DuckDuckGo: Botnet challenge detected");
            }
        }
        catch (System.Text.Json.JsonException ex)
        {
            logger.LogError(ex, "DuckDuckGo: Error parsing JSON response");
        }

        return imageUrls;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient(HttpClientHandler);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(USER_AGENT);
        client.DefaultRequestHeaders.Referrer = new Uri(REFERRER);
        client.DefaultRequestHeaders.Accept.ParseAdd(ACCEPT);
        return client;
    }
    
    private static async Task<string> MakeRequestAsync(string url, CancellationToken cancellationToken, bool ignoreContentType = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (ignoreContentType)
            request.Headers.Accept.ParseAdd("*/*");
        
        using var response = await HttpClient.SendAsync(request, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    
}