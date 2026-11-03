namespace PokemonDex.Web.Combat;

public sealed record DuelOutcome(bool Win, int Turns, double MyHpPct, double OppHpPct, string BestMove, int BestMoveNo);

/// <summary>两回合 1v1 模拟；每次攻击都调用 DamageEngine，不复制伤害公式。</summary>
public static class DuelSimulator
{
    public static DuelOutcome Simulate(
        Combatant attacker,
        Combatant defender,
        IReadOnlyList<MoveSpec> attackerMoves,
        IReadOnlyList<MoveSpec> defenderMoves,
        BattleContext context,
        int maxTurns = 2)
    {
        var maxMyHp = StatMath.Hp(attacker.BaseHp, attacker.Level, StatMath.Sp(attacker, "hp"));
        var maxOppHp = StatMath.Hp(defender.BaseHp, defender.Level, StatMath.Sp(defender, "hp"));
        var myHp = (double)maxMyHp;
        var oppHp = (double)maxOppHp;
        var best = "";
        var bestNo = 0;
        var turns = 0;

        while (myHp > 0 && oppHp > 0 && turns < maxTurns)
        {
            turns++;
            var myMove = BestMove(attacker, defender, attackerMoves, context, myHp / maxMyHp, oppHp / maxOppHp);
            var oppMove = BestMove(defender, attacker, defenderMoves, context, oppHp / maxOppHp, myHp / maxMyHp);
            if (myMove == null) break;
            if (oppMove == null)
            {
                var only = DamageEngine.Calculate(attacker, defender, myMove, context);
                best = only.Move;
                bestNo = only.MoveNo;
                oppHp -= (only.MinDamage + only.MaxDamage) / 2.0;
                continue;
            }

            var playerFirst = EffectiveSpeed(attacker) >= EffectiveSpeed(defender);
            var order = playerFirst
                ? new[] { (IsPlayer: true, Move: myMove), (IsPlayer: false, Move: oppMove) }
                : new[] { (IsPlayer: false, Move: oppMove), (IsPlayer: true, Move: myMove) };

            foreach (var action in order)
            {
                if (action.IsPlayer)
                {
                    if (oppHp <= 0) break;
                    var hit = DamageEngine.Calculate(attacker, defender, action.Move, context);
                    best = hit.Move;
                    bestNo = hit.MoveNo;
                    oppHp -= (hit.MinDamage + hit.MaxDamage) / 2.0;
                }
                else
                {
                    if (myHp <= 0) break;
                    var hit = DamageEngine.Calculate(defender, attacker, action.Move, context);
                    myHp -= (hit.MinDamage + hit.MaxDamage) / 2.0;
                }
            }
        }

        var win = myHp > 0 && oppHp <= 0 && turns <= maxTurns;
        return new DuelOutcome(
            win,
            turns,
            Math.Round(Math.Clamp(myHp, 0, maxMyHp) * 100.0 / maxMyHp, 1),
            Math.Round(Math.Clamp(oppHp, 0, maxOppHp) * 100.0 / maxOppHp, 1),
            best,
            bestNo);
    }

    private static MoveSpec? BestMove(
        Combatant attacker,
        Combatant defender,
        IReadOnlyList<MoveSpec> moves,
        BattleContext context,
        double attackerHpPct,
        double defenderHpPct)
    {
        MoveSpec? best = null;
        double bestDamage = -1;
        var oldAttackerHp = attacker.HpPercent;
        var oldDefenderHp = defender.HpPercent;
        attacker.HpPercent = Math.Clamp((int)Math.Floor(attackerHpPct * 100), 1, 100);
        defender.HpPercent = Math.Clamp((int)Math.Floor(defenderHpPct * 100), 1, 100);
        try
        {
            foreach (var move in moves.Where(m => !m.IsStatus))
            {
                var result = DamageEngine.Calculate(attacker, defender, move, context);
                var damage = result.Effectiveness <= 0 ? 0 : (result.MinDamage + result.MaxDamage) / 2.0;
                if (damage > bestDamage)
                {
                    bestDamage = damage;
                    best = move;
                }
            }
        }
        finally
        {
            attacker.HpPercent = oldAttackerHp;
            defender.HpPercent = oldDefenderHp;
        }
        return best;
    }

    private static double EffectiveSpeed(Combatant c)
    {
        var stat = StatMath.Stat(c.BaseSpe, c.Level, StatMath.Sp(c, "spe"));
        stat = (int)Math.Floor(stat * StatMath.NatureMultiplier(c.Nature, "spe"));
        var value = stat * StatMath.Boost(c.SpeBoost);
        if (string.Equals(c.Item, "choice-scarf", StringComparison.OrdinalIgnoreCase)) value *= 1.5;
        return value;
    }
}
