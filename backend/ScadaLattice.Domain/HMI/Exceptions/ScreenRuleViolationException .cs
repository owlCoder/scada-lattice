using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Domain.HMI.Exceptions
{
    public sealed class ScreenRuleViolationException : ScreenDomainException
    {
        public ScreenRuleViolationException(string code, string message) : base(code, message) { }
    }
}
