using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Domain.HMI.Exceptions
{
    public abstract class ScreenDomainException : Exception
    {
        public string Code { get; }

        protected ScreenDomainException(string code, string message, Exception? innerException = null)
            : base(message, innerException)
        {
            Code = code;
        }
    }
}
