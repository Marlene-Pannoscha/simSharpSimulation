using System;

namespace simSharpSimulation
{
    internal sealed partial class PatientenTagesablauf
    {
        private readonly Random rnd;
        private readonly SimulationsDaten daten;
        internal PersonalRollenPool? Personalpool { get; }
        internal Aufnahmeprognose Aufnahme { get; }
        private readonly PrognoseRessourcenStatus rezeptionStatus;
        private readonly PrognoseRessourcenStatus schwesterStatus;
        private readonly PrognoseRessourcenStatus arztStatus;

        internal PatientenTagesablauf(Random rnd, SimulationsDaten daten, Tagesressourcen ressourcen,
            PersonalRollenPool? personalpool = null)
        {
            this.rnd = rnd;
            this.daten = daten;
            Personalpool = personalpool;
            Aufnahme = new Aufnahmeprognose(daten);
            rezeptionStatus = ressourcen.RezeptionStatus;
            schwesterStatus = ressourcen.SchwesterStatus;
            arztStatus = ressourcen.ArztStatus;
        }
    }
}
