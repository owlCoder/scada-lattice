using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Exceptions
{
    public sealed class HmiConcurrencyException : Exception
    {
        public Guid ScreenId { get; }
        public int ExpectedEditVersion { get; }
        public int? CurrentEditVersion { get; }

        public HmiConcurrencyException(Guid screenId, int expectedEditVersion, int? currentEditVersion)
            : base($"Ekran '{screenId}' je izmenjen. Očekivana verzija {expectedEditVersion}, " +
                   $"aktuelna {currentEditVersion?.ToString() ?? "nepoznata"}.")
        {
            ScreenId = screenId;
            ExpectedEditVersion = expectedEditVersion;
            CurrentEditVersion = currentEditVersion;
        }
    }
}
