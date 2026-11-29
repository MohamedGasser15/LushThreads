using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.ProductAnalytics
{
    public class SalesByCategoryData
    {
        public List<string> CategoryNames { get; set; } = new();
        public List<int> SalesCounts { get; set; } = new();
        public List<decimal> Revenue { get; set; } = new();
        public List<string> Colors { get; set; } = new();
        public int TotalSales { get; set; }
    }
}
