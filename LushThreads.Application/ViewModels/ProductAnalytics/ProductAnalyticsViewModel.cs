using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.ProductAnalytics
{
    public class ProductAnalyticsViewModel
    {
        public KeyMetrics KeyMetrics { get; set; } = new();
        public TopProductsData TopProducts { get; set; } = new();
        public InventoryStatusData InventoryStatus { get; set; } = new();
        public SalesByCategoryData SalesByCategory { get; set; } = new();
        public List<LowStockItem> LowStockItems { get; set; } = new();
    }
}
