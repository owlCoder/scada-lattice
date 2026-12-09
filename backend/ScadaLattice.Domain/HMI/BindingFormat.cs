using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ScadaLattice.Domain.HMI
{
    public sealed class BindingFormat
    {
        [JsonPropertyName("decimals")]
        public int Decimals { get; init; }

        [JsonPropertyName("suffix")]
        public string Suffix { get; init; } = string.Empty;
    }
}
