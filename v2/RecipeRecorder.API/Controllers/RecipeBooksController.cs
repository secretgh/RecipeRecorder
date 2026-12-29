using Microsoft.AspNetCore.Mvc;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class RecipeBooksController : ControllerBase
    {
        private readonly IRecipeBookService _service;

        public RecipeBooksController(IRecipeBookService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<List<RecipeBookDto>>> GetAll() => await _service.GetAllAsync();

        [HttpGet("{id}")]
        public async Task<ActionResult<RecipeBookDto>> Get(int id)
        {
            var book = await _service.GetByIdAsync(id);
            return book is null ? NotFound() : Ok(book);
        }

        [HttpPost]
        public async Task<ActionResult<RecipeBookDto>> Create(RecipeBookDto dto)
        {
            try
            {
                var created = await _service.CreateAsync(dto);
                return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpPut("{id}")]
        public async Task<ActionResult> Update(int id, RecipeBookDto dto)
        {
            try
            {
                return await _service.UpdateAsync(id, dto) ? NoContent() : NotFound();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpDelete("{id}")]
        public async Task<ActionResult> Delete(int id)
        {
            return await _service.DeleteAsync(id) ? NoContent() : NotFound();
        }

        /// <summary>Adds a recipe to the book by hand.</summary>
        [HttpPost("{id}/recipes/{recipeId}")]
        public async Task<ActionResult> AddRecipe(int id, int recipeId)
        {
            return await _service.AddRecipeAsync(id, recipeId) ? NoContent() : NotFound();
        }

        /// <summary>Removes a recipe from the book (blacklists it if a live tag rule matches it).</summary>
        [HttpDelete("{id}/recipes/{recipeId}")]
        public async Task<ActionResult> RemoveRecipe(int id, int recipeId)
        {
            return await _service.RemoveRecipeAsync(id, recipeId) ? NoContent() : NotFound();
        }
    }
}
