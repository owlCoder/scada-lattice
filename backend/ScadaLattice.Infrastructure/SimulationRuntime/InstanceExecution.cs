using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.SimulationRuntime
{
    internal sealed class InstanceExecution
    {
        public Guid ProjectId { get; }
        public Guid InstanceId { get; }

        public InstanceExecution(Guid projectId, Guid instanceId) 
        {
            ProjectId = projectId;
            InstanceId = instanceId;
        }

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public ISimulatorModel? Model { get; set; }
        public SimulatorInstance? LatestInstance { get; set; }
        public TimeSpan SimulatedTime { get; set; } = TimeSpan.Zero;
        public bool IsTickingEnabled { get; set; }
        public bool HasFaulted { get; set; }
        public long Sequence { get; set; }
    }
}
