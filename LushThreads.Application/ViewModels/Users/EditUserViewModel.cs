using LushThreads.Application.ViewModels.Common;
using System.ComponentModel.DataAnnotations;

namespace LushThreads.Application.ViewModels.Users
{
    /// <summary>
    /// Dedicated input/edit ViewModel for Admin user editing to prevent overposting.
    /// </summary>
    public class EditUserViewModel
    {
        [Required]
        public string Id { get; set; } = string.Empty;

        [Required(ErrorMessage = "Name is required.")]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;

        public string? Email { get; set; }

        [Required(ErrorMessage = "Role is required.")]
        public string RoleId { get; set; } = string.Empty;

        public IEnumerable<SelectOptionDto>? RoleList { get; set; }
    }
}
