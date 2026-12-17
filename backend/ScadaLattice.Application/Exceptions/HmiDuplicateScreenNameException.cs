using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Exceptions
{
    /// <summary>Ekran sa istim nazivom već postoji u projektu. Adapter vraća 409 ili 422.</summary>
    public sealed class HmiDuplicateScreenNameException : Exception
    {
        public Guid ProjectId { get; }
        public string Name { get; }

        public HmiDuplicateScreenNameException(Guid projectId, string name)
            : base($"Ekran sa nazivom '{name}' već postoji u projektu.")
        {
            ProjectId = projectId;
            Name = name;
        }
    }
}
