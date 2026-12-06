#nullable enable

using System;
using System.Reflection;
using BluffHouse.Core;
using NUnit.Framework;

namespace BluffHouse.Tests.EditMode
{
    /// <summary>验证对局状态机和规则校验器返回的阶段错误码。</summary>
    public sealed class RuleValidatorPhaseTests
    {
        /// <summary>验证开局前通过公开入口提交三类命令都会返回阶段错误。</summary>
        [Test]
        public void Should_ReturnInvalidPhase_When_SubmittingCommandsInLobby()
        {
            MatchStateMachine match = CreateMatch(new MatchConfig { PlayerCount = 2 });

            Assert.AreEqual(MatchPhase.Lobby, match.Phase);
            AssertRejectedCommands(match, match.CurrentTurn.TurnSeq, ErrorCode.InvalidPhase);
        }

        /// <summary>验证对局结束后通过公开入口提交三类新命令都会返回对局已结束。</summary>
        [Test]
        public void Should_ReturnMatchEnded_When_SubmittingCommandsAfterMatchEnds()
        {
            MatchStateMachine match = CreateMatch(new MatchConfig { PlayerCount = 2, Chambers = 1, Bullets = 1 });
            match.Start();

            TurnContext firstTurn = match.CurrentTurn;
            int cardId = match.Players[firstTurn.Seat].Hand[0].Id;
            Assert.IsTrue(match.Submit(new PlayCardsCommand(firstTurn.TurnSeq, firstTurn.Seat, new[] { cardId })).Ok);

            TurnContext challengeTurn = match.CurrentTurn;
            Assert.IsTrue(match.Submit(new ChallengeCommand(challengeTurn.TurnSeq, challengeTurn.Seat)).Ok);
            Assert.AreEqual(MatchPhase.Ended, match.Phase);

            // 使用新的回合序号，让提交进入阶段校验。
            AssertRejectedCommands(match, challengeTurn.TurnSeq + 1, ErrorCode.MatchEnded);
        }

        /// <summary>验证三个校验器在所有非行动阶段优先返回对应的阶段错误。</summary>
        [TestCase(MatchPhase.Lobby, ErrorCode.InvalidPhase)]
        [TestCase(MatchPhase.Dealing, ErrorCode.InvalidPhase)]
        [TestCase(MatchPhase.Resolving, ErrorCode.InvalidPhase)]
        [TestCase(MatchPhase.Roulette, ErrorCode.InvalidPhase)]
        [TestCase(MatchPhase.RoundReset, ErrorCode.InvalidPhase)]
        [TestCase(MatchPhase.Ended, ErrorCode.MatchEnded)]
        public void Should_ReturnExpectedPhaseError_When_ValidatingOutsideAwaitingPlay(MatchPhase phase, ErrorCode expected)
        {
            MatchConfig config = new MatchConfig { PlayerCount = 2 };
            MatchStateMachine match = CreateMatch(config);
            TurnContext turn = match.CurrentTurn;
            int mismatchedTurnSeq = turn.TurnSeq + 1;

            AssertValidationError("ValidatePlay", expected, phase, turn, config, match.Players,
                new PlayCardsCommand(mismatchedTurnSeq, turn.Seat, Array.Empty<int>()));
            AssertValidationError("ValidateChallenge", expected, phase, turn, -1, 0,
                new ChallengeCommand(mismatchedTurnSeq, turn.Seat));
            AssertValidationError("ValidatePass", expected, phase, turn, match.Players,
                new PassCommand(mismatchedTurnSeq, turn.Seat));
        }

        private static MatchStateMachine CreateMatch(MatchConfig config) =>
            new MatchStateMachine(config, new[] { "A", "B" }, 55, new EventLog());

        private static void AssertRejectedCommands(MatchStateMachine match, int turnSeq, ErrorCode expected)
        {
            int seat = match.CurrentTurn.Seat;
            Assert.AreEqual(expected, match.Submit(new PlayCardsCommand(turnSeq, seat, Array.Empty<int>())).Code);
            Assert.AreEqual(expected, match.Submit(new ChallengeCommand(turnSeq, seat)).Code);
            Assert.AreEqual(expected, match.Submit(new PassCommand(turnSeq, seat)).Code);
        }

        private static void AssertValidationError(string methodName, ErrorCode expected, params object[] arguments)
        {
            Type validator = typeof(MatchStateMachine).Assembly.GetType("BluffHouse.Core.RuleValidator", throwOnError: true)!;
            MethodInfo? method = validator.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method, methodName);
            Assert.AreEqual(expected, method!.Invoke(null, arguments), methodName);
        }
    }
}
