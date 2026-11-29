using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.UserAnalytics
{
    public class UserAnalyticsViewModel
    {
        public UserGrowthViewModel UserGrowth { get; set; } = new();
        public UserRolesDistributionViewModel RolesDistribution { get; set; } = new();
        public UserStatusViewModel AccountStatus { get; set; } = new();
        public RegistrationSourcesViewModel RegistrationSources { get; set; } = new();
        public RecentActivityViewModel RecentActivity { get; set; } = new();
        public int TotalUsers { get; set; }
    }
}
