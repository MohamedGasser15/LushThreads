using LushThreads.Domain.Entites;

namespace LushThreads.Application.Helpers
{
    /// <summary>
    /// Centralizes server-side order pricing, tax, shipping, and minor-unit conversions
    /// using decimal arithmetic internally to prevent floating-point drift.
    /// </summary>
    public static class OrderPricingCalculator
    {
        public const decimal FreeShippingThreshold = 100m;
        public const decimal StandardShippingFee = 10m;
        public const decimal TaxRate = 0.08m;

        public sealed record OrderTotals(
            decimal Subtotal,
            decimal ShippingFee,
            decimal Tax,
            decimal Total);

        public static OrderTotals Calculate(IEnumerable<CartItem> cartItems)
        {
            decimal subtotal = 0m;
            foreach (var item in cartItems)
            {
                if (item.Product == null)
                    throw new InvalidOperationException($"Product information missing for cart item {item.Id}.");
                if (item.Quantity <= 0)
                    throw new InvalidOperationException("Cart item quantity must be greater than zero.");

                var unitPrice = Math.Round(item.Product.Product_Price, 2, MidpointRounding.AwayFromZero);
                subtotal += unitPrice * item.Quantity;
            }

            subtotal = Math.Round(subtotal, 2, MidpointRounding.AwayFromZero);
            decimal shippingFee = subtotal > FreeShippingThreshold ? 0m : StandardShippingFee;
            decimal tax = Math.Round(subtotal * TaxRate, 2, MidpointRounding.AwayFromZero);
            decimal total = Math.Round(subtotal + shippingFee + tax, 2, MidpointRounding.AwayFromZero);

            return new OrderTotals(subtotal, shippingFee, tax, total);
        }

        public static long ToMinorUnits(decimal amount) =>
            (long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);
    }
}
