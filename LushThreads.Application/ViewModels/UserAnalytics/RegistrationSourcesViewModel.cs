using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Application.ViewModels.UserAnalytics
{
    public class RegistrationSourcesViewModel
    {
        public List<string> Sources { get; set; } = new();
        public List<int> Counts { get; set; } = new();
        public List<string> Colors { get; set; } = new();
    }
}
