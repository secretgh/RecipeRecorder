using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Shared.DTOs;
using System.Net.Http.Json;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// Client-side <see cref="IRecipeBookService"/> that calls the REST API over HTTP.
    /// Uses the same per-request base address as <see cref="RecipeAppService"/>.
    /// </summary>
    public class RecipeBookAppService : IRecipeBookService
    {
        private readonly HttpClient _client;
        private readonly IApiSettings _settings;

        public RecipeBookAppService(HttpClient client, IApiSettings settings)
        {
            _client = client;
            _settings = settings;

            if (!_client.DefaultRequestHeaders.Contains("X-Tunnel-Skip-AntiPhishing-Page"))
                _client.DefaultRequestHeaders.Add("X-Tunnel-Skip-AntiPhishing-Page", "true");
        }

        private async Task<Uri> UrlAsync(string relativePath)
        {
            var baseAddress = await _settings.GetBaseAddressAsync();
            return new Uri(baseAddress, relativePath);
        }

        public async Task<List<RecipeBookDto>> GetAllAsync()
        {
            return await _client.GetFromJsonAsync<List<RecipeBookDto>>(await UrlAsync("api/recipebooks"))
                   ?? new List<RecipeBookDto>();
        }

        public async Task<RecipeBookDto?> GetByIdAsync(int id)
        {
            var response = await _client.GetAsync(await UrlAsync($"api/recipebooks/{id}"));
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<RecipeBookDto>();
        }

        public async Task<RecipeBookDto> CreateAsync(RecipeBookDto dto)
        {
            var response = await _client.PostAsJsonAsync(await UrlAsync("api/recipebooks"), dto);
            await ThrowIfFailedAsync(response);
            return await response.Content.ReadFromJsonAsync<RecipeBookDto>()
                   ?? throw new Exception("Failed to create recipe book");
        }

        public async Task<bool> UpdateAsync(int id, RecipeBookDto dto)
        {
            var response = await _client.PutAsJsonAsync(await UrlAsync($"api/recipebooks/{id}"), dto);
            if (response.StatusCode == System.Net.HttpStatusCode.BadRequest) await ThrowIfFailedAsync(response);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var response = await _client.DeleteAsync(await UrlAsync($"api/recipebooks/{id}"));
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> AddRecipeAsync(int bookId, int recipeId)
        {
            var response = await _client.PostAsync(await UrlAsync($"api/recipebooks/{bookId}/recipes/{recipeId}"), null);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> RemoveRecipeAsync(int bookId, int recipeId)
        {
            var response = await _client.DeleteAsync(await UrlAsync($"api/recipebooks/{bookId}/recipes/{recipeId}"));
            return response.IsSuccessStatusCode;
        }

        /// <summary>Throws with the API's validation message (HTTP 400 body) when present.</summary>
        private static async Task ThrowIfFailedAsync(HttpResponseMessage response)
        {
            if (response.IsSuccessStatusCode) return;

            if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                var message = (await response.Content.ReadAsStringAsync()).Trim('"');
                if (!string.IsNullOrWhiteSpace(message)) throw new InvalidOperationException(message);
            }
            response.EnsureSuccessStatusCode();
        }
    }
}
