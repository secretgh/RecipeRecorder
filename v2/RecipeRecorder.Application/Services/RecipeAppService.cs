using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Shared.DTOs;
using System.Net.Http.Json;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// Client-side IRecipeService that calls the REST API over HTTP.
    /// The API base address comes from <see cref="IApiSettings"/> and is read on
    /// every request, so changing it on the Config page applies immediately.
    /// </summary>
    public class RecipeAppService : IRecipeService
    {
        private readonly HttpClient _client;
        private readonly IApiSettings _settings;

        public RecipeAppService(HttpClient client, IApiSettings settings)
        {
            _client = client;
            _settings = settings;

            // Dev Tunnels shows an interstitial warning page to browsers on first visit.
            // This header makes the tunnel pass API calls straight through. Other hosts ignore it.
            if (!_client.DefaultRequestHeaders.Contains("X-Tunnel-Skip-AntiPhishing-Page"))
                _client.DefaultRequestHeaders.Add("X-Tunnel-Skip-AntiPhishing-Page", "true");
        }

        /// <summary>Builds an absolute URI from the current base address and a relative path.</summary>
        private async Task<Uri> UrlAsync(string relativePath)
        {
            var baseAddress = await _settings.GetBaseAddressAsync();
            return new Uri(baseAddress, relativePath);
        }

        public async Task<List<RecipeDto>> GetAllAsync()
        {
            return await _client.GetFromJsonAsync<List<RecipeDto>>(await UrlAsync("api/recipes"))
                   ?? new List<RecipeDto>();
        }

        public async Task<RecipeDto?> GetByIdAsync(int id)
        {
            return await _client.GetFromJsonAsync<RecipeDto>(await UrlAsync($"api/recipes/{id}"));
        }

        public async Task<RecipeDto> CreateAsync(RecipeDto dto)
        {
            var response = await _client.PostAsJsonAsync(await UrlAsync("api/recipes"), dto);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<RecipeDto>()
                   ?? throw new Exception("Failed to create recipe");
        }

        public async Task<bool> UpdateAsync(int id, RecipeDto dto)
        {
            var response = await _client.PutAsJsonAsync(await UrlAsync($"api/recipes/{id}"), dto);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var response = await _client.DeleteAsync(await UrlAsync($"api/recipes/{id}"));
            return response.IsSuccessStatusCode;
        }

        public async Task<List<IngredientDto>> SearchIngredientsAsync(string query, int limit)
        {
            var url = await UrlAsync($"api/ingredients/search?query={Uri.EscapeDataString(query)}&limit={limit}");
            return await _client.GetFromJsonAsync<List<IngredientDto>>(url) ?? new List<IngredientDto>();
        }

        public async Task<List<IngredientDto>> GetAllIngredientsAsync()
        {
            return await _client.GetFromJsonAsync<List<IngredientDto>>(await UrlAsync("api/ingredients"))
                   ?? new List<IngredientDto>();
        }

        public async Task<bool> ConsolidateIngredientsAsync(int keepId, List<int> mergeIds)
        {
            var request = new ConsolidateIngredientsRequest { KeepId = keepId, MergeIds = mergeIds };
            var response = await _client.PostAsJsonAsync(await UrlAsync("api/ingredients/consolidate"), request);
            return response.IsSuccessStatusCode;
        }

        public async Task<ImportedRecipeResult> ImportFromUrlAsync(string url)
        {
            try
            {
                var response = await _client.PostAsJsonAsync(await UrlAsync("api/import/url"), new { Url = url });
                if (!response.IsSuccessStatusCode)
                    return new ImportedRecipeResult
                    {
                        SourceUrl  = url,
                        FetchError = $"Import API returned {(int)response.StatusCode}."
                    };

                return await response.Content.ReadFromJsonAsync<ImportedRecipeResult>()
                       ?? new ImportedRecipeResult { SourceUrl = url, FetchError = "Empty response from import API." };
            }
            catch (Exception ex)
            {
                return new ImportedRecipeResult { SourceUrl = url, FetchError = ex.Message };
            }
        }
    }
}
