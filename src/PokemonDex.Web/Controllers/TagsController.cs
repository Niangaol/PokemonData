using Microsoft.AspNetCore.Mvc;
using PokemonDex.Core.Store;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/tags")]
public class TagsController : ControllerBase
{
    private readonly IUserStore _userStore;

    public TagsController(IUserStore userStore)
    {
        _userStore = userStore;
    }

    [HttpGet]
    public ActionResult<IReadOnlyList<string>> GetAll() => Ok(_userStore.GetTags());

    [HttpGet("{tag}/pokemon")]
    public ActionResult<IReadOnlyList<int>> GetByTag(string tag) => Ok(_userStore.GetPokemonIdsByTag(tag));

    [HttpPost]
    public ActionResult Add([FromBody] TagRequest req)
    {
        if (string.IsNullOrWhiteSpace(req?.Name))
            return BadRequest(new { message = "标签名不能为空" });
        _userStore.AddTag(req.Name);
        return Ok();
    }

    [HttpDelete("{tag}")]
    public ActionResult Delete(string tag)
    {
        _userStore.DeleteTag(tag);
        return Ok();
    }

    [HttpPost("pokemon/{nationalNo:int}")]
    public ActionResult SetForPokemon(int nationalNo, [FromBody] TagRequest req)
    {
        var tags = req?.Names ?? Array.Empty<string>();
        _userStore.SetPokemonTags(nationalNo, tags);
        return Ok();
    }

    [HttpGet("pokemon/{nationalNo:int}")]
    public ActionResult<IReadOnlyList<string>> GetForPokemon(int nationalNo)
        => Ok(_userStore.GetPokemonTags(nationalNo));

    public class TagRequest
    {
        public string? Name { get; set; }
        public string[]? Names { get; set; }
    }
}
