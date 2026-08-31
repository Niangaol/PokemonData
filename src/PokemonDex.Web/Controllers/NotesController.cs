using Microsoft.AspNetCore.Mvc;
using PokemonDex.Core.Data;
using PokemonDex.Core.Store;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/notes")]
public class NotesController : ControllerBase
{
    private readonly IUserStore _userStore;

    public NotesController(IUserStore userStore)
    {
        _userStore = userStore;
    }

    [HttpGet("{nationalNo:int}")]
    public ActionResult<string?> Get(int nationalNo) => Ok(_userStore.GetNote(nationalNo));

    [HttpPost("{nationalNo:int}")]
    public ActionResult Set(int nationalNo, [FromBody] NoteRequest req)
    {
        _userStore.SetNote(nationalNo, req?.Note ?? "");
        return Ok();
    }

    public class NoteRequest
    {
        public string? Note { get; set; }
    }
}
