using LushThreads.Application.ViewModels.Common;
using LushThreads.Domain.Entites;

namespace LushThreads.Application.ViewModels.Products
{
    public class ProductViewModel
    {
        public Product Product { get; set; } = new();
        public IEnumerable<SelectOptionDto> BrandList { get; set; } = Enumerable.Empty<SelectOptionDto>();
        public IEnumerable<SelectOptionDto> CategoryList { get; set; } = Enumerable.Empty<SelectOptionDto>();
        public List<Stock> Stocks { get; set; } = new List<Stock>();
    }
}
