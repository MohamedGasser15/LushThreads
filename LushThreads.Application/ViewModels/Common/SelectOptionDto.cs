namespace LushThreads.Application.ViewModels.Common
{
    /// <summary>
    /// Framework-independent dropdown option DTO replacing MVC SelectListItem in Application.
    /// </summary>
    public sealed record SelectOptionDto(string Value, string Text);
}
