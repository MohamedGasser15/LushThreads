using LushThreads.Application.Helpers;
using LushThreads.Domain.Entites;

namespace LushThreads.Application.ViewModels.Cart
{
    public class CartViewModel
    {
        public IEnumerable<CartItem> Items { get; set; } = Enumerable.Empty<CartItem>();
        public OrderHeader OrderHeader { get; set; } = new();
        public ApplicationUser? User { get; set; }

        // Calculated properties (consistent decimal arithmetic)
        public decimal Subtotal => Items != null ? OrderPricingCalculator.Calculate(Items).Subtotal : 0m;
        public decimal ShippingFee => Items != null ? OrderPricingCalculator.Calculate(Items).ShippingFee : 0m;
        public decimal Tax => Items != null ? OrderPricingCalculator.Calculate(Items).Tax : 0m;
        public decimal Total => Items != null ? OrderPricingCalculator.Calculate(Items).Total : 0m;
        public int TotalItems => Items?.Sum(i => i.Quantity) ?? 0;
    }
}
