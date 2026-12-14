using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MGAutoSell.AI
{
    /// <summary>
    /// JobDriver that moves a colonist to a visiting trader or comms console, waits if contacting orbital ships,
    /// and executes automated trade deals.
    /// </summary>
    public class JobDriver_Barter : JobDriver
    {
        /// <inheritdoc />
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.GetTarget(TargetIndex.A), job, errorOnFailed: errorOnFailed);

        /// <inheritdoc />
        protected override IEnumerable<Toil> MakeNewToils()
        {
            var autoSell = this;
            autoSell.FailOnDespawnedNullOrForbidden(TargetIndex.A);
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

            yield return DoTrade(failOn);
        }

        private Toil DoTrade(Func<bool> failOn)
        {
            var trade = ToilMaker.MakeToil();
            trade.activeSkill = () => SkillDefOf.Social;
            trade.FailOn(failOn);
            trade.finishActions =
            [
                () =>
                {
                    var actor = trade.actor;
                    switch (TargetThingA)
                    {
                        case Building_CommsConsole:
                            TradeDealProcessor.DoTradeShips(actor);
                            break;
                        case Pawn trader:
                            TradeDealProcessor.DoTrade(actor, trader);
                            break;
                    }
                }
            ];

            return trade;
        }
    }
}
