using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aethercrown.Core.Rules
{
    /// <summary>
    /// Immutable parsed representation of a single DSL command call such as Summon(SOL_T01,1) or DamageUnit(3).
    /// </summary>
    public sealed class EffectCommandNode
    {
        /// <summary>Gets the command kind.</summary>
        public EffectCommandType CommandType { get; }

        /// <summary>Gets the raw command name.</summary>
        public string CommandName { get; }

        /// <summary>Gets the string argument (used for CardId in Summon(cardId, count)).</summary>
        public string StringArg { get; }

        /// <summary>Gets the first integer argument (damage, draw count, attack delta, soul amount, summon count, etc.).</summary>
        public int IntArg0 { get; }

        /// <summary>Gets the second integer argument (health delta in Buff commands).</summary>
        public int IntArg1 { get; }

        /// <summary>
        /// Initializes a new <see cref="EffectCommandNode"/>.
        /// </summary>
        public EffectCommandNode(
            EffectCommandType commandType,
            string commandName,
            string stringArg,
            int intArg0,
            int intArg1)
        {
            CommandType = commandType;
            CommandName = commandName ?? string.Empty;
            StringArg = stringArg ?? string.Empty;
            IntArg0 = intArg0;
            IntArg1 = intArg1;
        }
    }

    /// <summary>
    /// Immutable parsed representation of a single DSL clause (Trigger:[Condition:]Cmd1;Cmd2;...).
    /// </summary>
    public sealed class EffectClause
    {
        private readonly EffectCommandNode[] _commands;

        /// <summary>Gets the trigger hook that activates this clause.</summary>
        public TriggerType Trigger { get; }

        /// <summary>Gets the optional condition gate (IfRally, IfFlourish, IfApex, or None).</summary>
        public EffectConditionType Condition { get; }

        /// <summary>Gets the numeric parameter for parameterized conditions (IfRally(X), IfFlourish(X)).</summary>
        public int ConditionParameter { get; }

        /// <summary>Gets the ordered sequence of commands executed when this clause fires.</summary>
        public IReadOnlyList<EffectCommandNode> Commands { get; }

        /// <summary>Gets the raw clause string.</summary>
        public string RawClause { get; }

        /// <summary>
        /// Initializes a new <see cref="EffectClause"/>.
        /// </summary>
        public EffectClause(
            TriggerType trigger,
            EffectConditionType condition,
            int conditionParameter,
            EffectCommandNode[] commands,
            string rawClause)
        {
            Trigger = trigger;
            Condition = condition;
            ConditionParameter = conditionParameter;
            _commands = commands ?? Array.Empty<EffectCommandNode>();
            Commands = Array.AsReadOnly(_commands);
            RawClause = rawClause ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure C# zero-LINQ parser for the Aethercrown card effect DSL used in Docs/CARD_DATABASE.csv.
    /// Grammar: &lt;Trigger&gt;:[&lt;Condition&gt;:]&lt;Command&gt;(args)[;&lt;Command&gt;(args)...]
    /// </summary>
    public static class EffectScriptParser
    {
        /// <summary>
        /// Parses a single pipe-split DSL clause string into an immutable <see cref="EffectClause"/>.
        /// </summary>
        public static EffectClause ParseClause(string rawClause)
        {
            if (string.IsNullOrWhiteSpace(rawClause))
            {
                throw new ArgumentException("DSL clause cannot be null or empty.", nameof(rawClause));
            }

            string trimmed = rawClause.Trim();
            int firstColon = trimmed.IndexOf(':');
            if (firstColon <= 0)
            {
                throw new FormatException("Malformed DSL clause (missing trigger colon): '" + trimmed + "'.");
            }

            string triggerToken = trimmed.Substring(0, firstColon).Trim();
            TriggerType trigger = ParseTrigger(triggerToken);

            string remainder = trimmed.Substring(firstColon + 1).Trim();
            EffectConditionType condition = EffectConditionType.None;
            int conditionParameter = 0;

            int secondColon = FindTopLevelColon(remainder);
            string commandBody;
            if (secondColon >= 0)
            {
                string conditionToken = remainder.Substring(0, secondColon).Trim();
                ParseCondition(conditionToken, out condition, out conditionParameter);
                commandBody = remainder.Substring(secondColon + 1).Trim();
            }
            else
            {
                commandBody = remainder;
            }

            if (string.IsNullOrEmpty(commandBody))
            {
                throw new FormatException("DSL clause has empty command body: '" + trimmed + "'.");
            }

            string[] rawSteps = commandBody.Split(';');
            var commands = new EffectCommandNode[rawSteps.Length];
            for (int i = 0; i < rawSteps.Length; i++)
            {
                commands[i] = ParseCommand(rawSteps[i].Trim());
            }

            return new EffectClause(trigger, condition, conditionParameter, commands, trimmed);
        }

        /// <summary>
        /// Parses all clauses from a card state's <see cref="Cards.CardStateData.EffectScripts"/> list.
        /// </summary>
        public static EffectClause[] ParseClauses(IReadOnlyList<string> rawClauses)
        {
            if (rawClauses == null || rawClauses.Count == 0)
            {
                return Array.Empty<EffectClause>();
            }

            var result = new EffectClause[rawClauses.Count];
            for (int i = 0; i < rawClauses.Count; i++)
            {
                result[i] = ParseClause(rawClauses[i]);
            }

            return result;
        }

        /// <summary>
        /// Quickly checks whether a raw clause string begins with the specified <see cref="TriggerType"/>.
        /// </summary>
        public static bool ClauseMatchesTrigger(string rawClause, TriggerType trigger)
        {
            if (string.IsNullOrWhiteSpace(rawClause))
            {
                return false;
            }

            int colon = rawClause.IndexOf(':');
            if (colon <= 0)
            {
                return false;
            }

            string prefix = rawClause.Substring(0, colon).Trim();
            return string.Equals(prefix, trigger.ToString(), StringComparison.Ordinal);
        }

        private static int FindTopLevelColon(string text)
        {
            int depth = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;
                }
                else if (c == ':' && depth == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private static TriggerType ParseTrigger(string token)
        {
            if (string.IsNullOrEmpty(token) || char.IsDigit(token[0])
                || !Enum.TryParse(token, false, out TriggerType trigger)
                || !Enum.IsDefined(typeof(TriggerType), trigger))
            {
                throw new FormatException("Unknown DSL trigger '" + token + "'.");
            }

            return trigger;
        }

        private static void ParseCondition(string token, out EffectConditionType condition, out int parameter)
        {
            if (string.Equals(token, "IfApex", StringComparison.Ordinal))
            {
                condition = EffectConditionType.IfApex;
                parameter = 7;
                return;
            }

            int openParen = token.IndexOf('(');
            int closeParen = token.LastIndexOf(')');
            if (openParen <= 0 || closeParen != token.Length - 1)
            {
                throw new FormatException("Malformed DSL condition '" + token + "'.");
            }

            string name = token.Substring(0, openParen).Trim();
            string argStr = token.Substring(openParen + 1, closeParen - openParen - 1).Trim();

            if (!int.TryParse(argStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out parameter))
            {
                throw new FormatException("DSL condition '" + token + "' requires an integer parameter.");
            }

            if (string.Equals(name, "IfRally", StringComparison.Ordinal))
            {
                condition = EffectConditionType.IfRally;
                return;
            }

            if (string.Equals(name, "IfFlourish", StringComparison.Ordinal))
            {
                condition = EffectConditionType.IfFlourish;
                return;
            }

            throw new FormatException("Unknown DSL condition '" + name + "'.");
        }

        private static EffectCommandNode ParseCommand(string step)
        {
            int openParen = step.IndexOf('(');
            int closeParen = step.LastIndexOf(')');
            if (openParen <= 0 || closeParen != step.Length - 1)
            {
                throw new FormatException("Malformed DSL command '" + step + "'.");
            }

            string name = step.Substring(0, openParen).Trim();
            string rawArgs = step.Substring(openParen + 1, closeParen - openParen - 1).Trim();

            if (string.IsNullOrEmpty(name) || char.IsDigit(name[0])
                || !Enum.TryParse(name, false, out EffectCommandType cmdType)
                || !Enum.IsDefined(typeof(EffectCommandType), cmdType))
            {
                throw new FormatException("Unknown DSL command '" + name + "'.");
            }

            string[] args = string.IsNullOrEmpty(rawArgs)
                ? Array.Empty<string>()
                : rawArgs.Split(',');

            switch (cmdType)
            {
                // 0-argument commands
                case EffectCommandType.BounceAlly:
                case EffectCommandType.BounceEnemy:
                case EffectCommandType.DestroyRelic:
                case EffectCommandType.DestroyUnit:
                case EffectCommandType.EvolveAlly:
                    ExpectArgCount(name, args, 0);
                    return new EffectCommandNode(cmdType, name, string.Empty, 0, 0);

                // 1-int-argument commands
                case EffectCommandType.AddSoul:
                case EffectCommandType.AttuneCharge:
                case EffectCommandType.DamageAllEnemyUnits:
                case EffectCommandType.DamageLeader:
                case EffectCommandType.DamageOwnLeader:
                case EffectCommandType.DamageSelf:
                case EffectCommandType.DamageUnit:
                case EffectCommandType.Discard:
                case EffectCommandType.Draw:
                case EffectCommandType.GainEP:
                case EffectCommandType.GainMana:
                case EffectCommandType.HealLeader:
                case EffectCommandType.HealUnit:
                case EffectCommandType.RampMana:
                case EffectCommandType.SpendSoul:
                    ExpectArgCount(name, args, 1);
                    return new EffectCommandNode(cmdType, name, string.Empty, ParseIntArg(name, args[0]), 0);

                // 2-int-argument commands
                case EffectCommandType.BuffAllAllies:
                case EffectCommandType.BuffAlly:
                case EffectCommandType.BuffSelf:
                    ExpectArgCount(name, args, 2);
                    return new EffectCommandNode(
                        cmdType,
                        name,
                        string.Empty,
                        ParseIntArg(name, args[0]),
                        ParseIntArg(name, args[1]));

                // Summon(cardId, count)
                case EffectCommandType.Summon:
                    ExpectArgCount(name, args, 2);
                    string cardId = args[0].Trim();
                    if (string.IsNullOrEmpty(cardId))
                    {
                        throw new FormatException("Summon requires a non-empty CardId argument.");
                    }

                    return new EffectCommandNode(cmdType, name, cardId, ParseIntArg(name, args[1]), 0);

                default:
                    throw new FormatException("Unhandled DSL command '" + name + "'.");
            }
        }

        private static void ExpectArgCount(string commandName, string[] args, int expected)
        {
            if (args.Length != expected)
            {
                throw new FormatException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "DSL command '{0}' expects {1} argument(s), got {2}.",
                        commandName,
                        expected,
                        args.Length));
            }
        }

        private static int ParseIntArg(string commandName, string raw)
        {
            if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                throw new FormatException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "DSL command '{0}' expected integer argument, got '{1}'.",
                        commandName,
                        raw));
            }

            return value;
        }
    }
}
