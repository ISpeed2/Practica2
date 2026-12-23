using Microsoft.AspNetCore.Mvc;

namespace Sklad.Controllers;

public class ErrorController : Controller
{
    [HttpGet]
    public IActionResult Forbidden()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }
}
