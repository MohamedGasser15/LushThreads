using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.Auth
{
    public class VerifyEmailCodeViewModel
    {
        public string UserId { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Verification Code")]
        public string Code { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;

    }
}
