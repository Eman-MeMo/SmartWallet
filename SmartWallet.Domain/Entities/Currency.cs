using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Linq;

namespace SmartWallet.Domain.Entities
{
    public class Currency
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
    }
}
