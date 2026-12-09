using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Domain.HMI.Exceptions
{
    public sealed class ScreenVersionConflictException : ScreenDomainException
    {
        public int ExpectedVersion { get; }
        public int CurrentVersion { get; }

        public ScreenVersionConflictException(int expected, int current)
            : base("CONFLICT", $"Očekivana verzija {expected}, aktuelna je {current}.")
        {
            ExpectedVersion = expected;
            CurrentVersion = current;
        }
    }
}
