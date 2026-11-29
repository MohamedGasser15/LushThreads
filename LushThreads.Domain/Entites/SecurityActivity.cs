using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LushThreads.Domain.Entites
{
    public class SecurityActivity
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public required string UserId { get; set; }
        public required string ActivityType { get; set; }
        public required string Description { get; set; }
        public DateTime ActivityDate { get; set; } = DateTime.Now;
        public required string IpAddress { get; set; }
    }
}
