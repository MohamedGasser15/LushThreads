using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.Home
{
    public class HomeViewModel
    {
        public int Product_Id { get; set; }
        public string Product_Name { get; set; } = string.Empty;
        public string imgUrl { get; set; } = string.Empty;
        public string BrandName { get; set; } = string.Empty;
        public bool IsFeatured { get; set; }
        public DateTime DateAdded { get; set; }
        public int Product_Rating { get; set; }
        public decimal Product_Price { get; set; }
        public List<string> AvailableSizes { get; set; } = new();
        public List<HomeViewModel> FeaturedProducts { get; set; } = new();
        public List<HomeViewModel> NewArrivals { get; set; } = new();
        public List<HomeViewModel> FilteredProducts { get; set; } = new();
    }
}
