using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MGAutoSell.AI
{
    /// <summary>
    /// Experimental job driver scaffolding for autonomous shuttle-based settlement trading.
    /// </summary>
    public class JobDriver_ShuttleBarter : JobDriver
    {
        /// <inheritdoc />
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.GetTarget(TargetIndex.A), job, errorOnFailed: errorOnFailed);

        /// <inheritdoc />
        protected override IEnumerable<Toil> MakeNewToils()
        {
            // TargetA = Comms console, TargetB = Passenger shuttle.
            var autoSell = this;
            autoSell.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            autoSell.FailOnDespawnedNullOrForbidden(TargetIndex.B);

            var failOn = () => pawn.IsPrisoner || pawn.Dead || pawn.IsBrokenDown() ||
                               TargetThingA is Building_CommsConsole { CanUseCommsNow: false } ||
                               (TargetThingA is Pawn { Spawned: false }) ||
                               Current.Game.GetComponent<TradeRulesGameComp>().tradeRules.Count == 0;
            autoSell.FailOn(failOn);

            yield return Toils_Goto.GotoThing(TargetIndex.A, TargetThingA is Building_CommsConsole ? PathEndMode.InteractionCell : PathEndMode.Touch)
                .FailOn(failOn);

            var wait = ToilMaker.MakeToil();
            wait.defaultCompleteMode = ToilCompleteMode.Delay;
            wait.activeSkill = () => SkillDefOf.Social;
            if (TargetThingA is Building_CommsConsole)
            {
                wait.defaultDuration = 600;
            }

            wait.FailOn(failOn);
            yield return wait.WithProgressBarToilDelay(TargetIndex.B, wait.defaultDuration);
        }
    }
}
