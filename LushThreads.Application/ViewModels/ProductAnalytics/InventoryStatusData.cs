using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.ProductAnalytics
{
    public class InventoryStatusData
    {
        public List<string> Statuses { get; set; } = new();
        public List<int> Counts { get; set; } = new();
        public List<string> Colors { get; set; } = new();
        public int TotalItems { get; set; }
    }
}
