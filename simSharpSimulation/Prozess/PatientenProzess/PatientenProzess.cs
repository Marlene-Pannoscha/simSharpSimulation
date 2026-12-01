using System;
using System.Threading.Tasks;
using SimSharp;

namespace simSharpSimulation
{
    internal sealed class PatientenProzess
    {
        private static readonly DateTime ErsterSimulationstag = new(2000, 1, 3);
        private const int PatientenIdAbstandProTag = 10_000;
        private readonly Random rnd;
        private readonly int personalSeed;
        // ROLLENWECHSEL - Eingabeplan bleibt konstant; Personalpool entsteht fuer jeden Tag neu.
        // null bedeutet bisherigen Ablauf. Ein Plan schaltet den gemeinsamen Personalbetrieb ein.
        private readonly PersonalEinsatzplan? personalEinsatzplan;
        public PersonalRollenPool? Personalpool { get; private set; }
        private readonly SimulationsDaten daten;

        // Schritt P1: Vorbereitung (Konstruktor)
        // Erhält einen Startwert für den Zufallsgenerator und ein Objekt zum Speichern der Ergebnisse.
        public PatientenProzess(int randomSeed, SimulationsDaten daten) : this(randomSeed, daten, null) { }

        public PatientenProzess(int randomSeed, SimulationsDaten daten, PersonalEinsatzplan? personalEinsatzplan)
        {
            rnd = new Random(randomSeed);
            this.daten = daten;
            this.personalEinsatzplan = personalEinsatzplan;
            personalSeed = randomSeed;
        }

        public void FuehreAus(int arbeitstage = 30)
        {
            FuehreAusAsync(arbeitstage, (env, dauer) =>
            {
                env.Run(dauer);
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();
        }

        internal async Task FuehreAusAsync(int arbeitstage, Func<Simulation, TimeSpan, Task> fuehreTagAus)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(arbeitstage);
            ArgumentNullException.ThrowIfNull(fuehreTagAus);

            var maximaleTagesdauer = TimeSpan.FromMinutes(
                SimulationKonfiguration.SIMULATIONSDAUER + SimulationKonfiguration.NACHLAUF_MINUTEN);

            for (int tag = 0; tag < arbeitstage; tag++)
            {
                var env = new Simulation(ErsterSimulationstag.AddDays(tag));
                var raeume = KonfigurationJsonExport.Finanzen.Fixkosten;
                var ressourcen = new Tagesressourcen(env,
                    ArztKonfiguration.ANZAHL_AERZTE,
                    SchwesterKonfiguration.ANZAHL_SCHWESTERN,
                    RezeptionKonfiguration.ANZAHL_REZEPTIONISTEN,
                    raeume.AnzahlBehandlungsraeumeArzt,
                    raeume.AnzahlBehandlungsraeumeSchwester);
                Personalpool = personalEinsatzplan is null ? null : new PersonalRollenPool(
                    env, personalEinsatzplan, unchecked(personalSeed * 397 + tag), SimulationKonfiguration.SIMULATIONSDAUER);
                var ablauf = new PatientenTagesablauf(rnd, daten, ressourcen, Personalpool);
                env.Process(ablauf.Aufnahme.PlaneAufnahmeprognose(env));
                int erstePatientId = (tag * PatientenIdAbstandProTag) + 1;
                env.Process(PatientenGenerator.Generiere(env, rnd, daten, erstePatientId,
                    patientId => ablauf.Patient(env, patientId, ressourcen)));

                await fuehreTagAus(env, maximaleTagesdauer);
            }
        }
    }
}
