using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.ProductAnalytics
{
    public class TopProductsData
    {
        public List<string> ProductNames { get; set; } = new();
        public List<int> SalesCounts { get; set; } = new();
        public List<decimal> RevenueGenerated { get; set; } = new();
        public int TotalSales { get; set; }
    }
}
