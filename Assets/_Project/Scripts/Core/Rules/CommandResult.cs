#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>命令提交执行结果，包含是否成功、错误码及本次产生的领域事件列表。</summary>
    public readonly struct CommandResult
    {
        private static readonly IReadOnlyList<DomainEvent> EmptyEvents = Array.Empty<DomainEvent>();

        /// <summary>是否执行成功。</summary>
        public bool Ok { get; }

        /// <summary>失败时的错误码；成功时为 ErrorCode.None。</summary>
        public ErrorCode Code { get; }

        /// <summary>是否命中已经提交的相同命令。</summary>
        public bool WasReplay { get; }

        /// <summary>本次命令产生的所有领域事件。</summary>
        public IReadOnlyList<DomainEvent> Events { get; }

        /// <summary>初始化命令结果。</summary>
        /// <param name="ok">是否成功。</param>
        /// <param name="code">错误码。</param>
        /// <param name="events">产生的事件集合。</param>
        public CommandResult(bool ok, ErrorCode code, IReadOnlyList<DomainEvent>? events)
            : this(ok, code, events, wasReplay: false)
        {
        }

        private CommandResult(bool ok, ErrorCode code, IReadOnlyList<DomainEvent>? events, bool wasReplay)
        {
            Ok = ok;
            Code = code;
            Events = events ?? EmptyEvents;
            WasReplay = wasReplay;
        }

        /// <summary>构造成功结果。</summary>
        /// <param name="events">产生的事件列表。</param>
        public static CommandResult Success(IReadOnlyList<DomainEvent> events)
        {
            return new CommandResult(true, ErrorCode.None, events);
        }

        /// <summary>确认已提交过的命令，返回成功且不重放领域事件。</summary>
        public static CommandResult AcceptedWithoutReplay() => new CommandResult(true, ErrorCode.None, EmptyEvents, wasReplay: true);

        /// <summary>构造失败结果。</summary>
        /// <param name="code">错误码。</param>
        public static CommandResult Failure(ErrorCode code)
        {
            return new CommandResult(false, code, EmptyEvents);
        }
    }
}
