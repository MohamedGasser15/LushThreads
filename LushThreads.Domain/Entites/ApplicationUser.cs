using Microsoft.AspNetCore.Identity;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Domain.Entites
{
    public class ApplicationUser : IdentityUser
    {
        [Required]
        public string Name { get; set; } = string.Empty;
        public string? PostalCode { get; set; }
        public string? Country { get; set; } = "Egypt";
        public string? StreetAddress { get; set; }
        public string? StreetAddress2 { get; set; }
        public string? SelectedAddress { get; set; }

        [NotMapped]
        public string? NewStreetAddress { get; set; }

        [NotMapped]
        public string? NewStreetAddress2 { get; set; }
        public string? PreferredLanguage { get; set; } = "en";
        public string? Currency { get; set; } = "USD";
        public string? PaymentMehtod { get; set; } = "Cash";
        public string? PreferredCarriers { get; set; } = "Bosta";
        public string? StripeCustomerId { get; set; }
        public List<PaymentMethod> PaymentMethods { get; set; } = new();
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        [NotMapped]
        public string? RoleId { get; set; }
        [NotMapped]
        public string? Role { get; set; }
        public virtual ICollection<CartItem> CartItems { get; set; } = new List<CartItem>();
    }
}
