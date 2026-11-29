using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Infrastructure.Configurations
{
    public class StripeSettings
    {
        public string? SecretKey { get; set; }
        public string? PublishKey { get; set; }
        public string? WebhookSecret { get; set; }
    }
}
