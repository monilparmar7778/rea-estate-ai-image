using Microsoft.AspNetCore.Mvc;
using RealEstateAI.Application.Common.Interfaces;

namespace RealEstateAI.Api.Controllers;

/// <summary>
/// Exposes the canonical language list (ILanguageService) so the frontend
/// - and any future phase - has one authoritative source instead of
/// hardcoding language metadata in multiple places. No auth required:
/// this is static reference data, not organization-scoped.
/// </summary>
[ApiController]
[Route("api/languages")]
public class LanguagesController : ControllerBase
{
    private readonly ILanguageService _languageService;

    public LanguagesController(ILanguageService languageService)
    {
        _languageService = languageService;
    }

    [HttpGet]
    public IActionResult List() => Ok(_languageService.GetSupportedLanguages());
}
