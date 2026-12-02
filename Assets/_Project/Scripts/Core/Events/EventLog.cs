#nullable enable

using System;
using System.Collections.Generic;

namespace BluffHouse.Core
{
    /// <summary>事件日志条目，按递增序号记录已发布的领域事件。</summary>
    public readonly struct EventLogEntry
    {
        /// <summary>事件顺序编号（从 1 开始递增）。</summary>
        public int Seq { get; }

        /// <summary>领域事件对象。</summary>
        public DomainEvent Event { get; }

        /// <summary>初始化事件日志条目。</summary>
        public EventLogEntry(int seq, DomainEvent domainEvent)
        {
            Seq = seq;
            Event = domainEvent ?? throw new ArgumentNullException(nameof(domainEvent));
        }
    }

    /// <summary>内存事件日志，实现 IEventSink，按序保存所有领域事件以供回放与测试断言。</summary>
    public sealed class EventLog : IEventSink
    {
        private readonly List<EventLogEntry> _entries = new List<EventLogEntry>();

        /// <summary>已记录的所有事件条目（只读）。</summary>
        public IReadOnlyList<EventLogEntry> Entries
        {
            get { return _entries; }
        }

        /// <summary>已记录的事件总数。</summary>
        public int Count
        {
            get { return _entries.Count; }
        }

        /// <summary>接收并顺序记录一条领域事件。</summary>
        /// <param name="domainEvent">要记录的领域事件。</param>
        public void Publish(DomainEvent domainEvent)
        {
            if (domainEvent == null)
            {
                throw new ArgumentNullException(nameof(domainEvent));
            }

            _entries.Add(new EventLogEntry(_entries.Count + 1, domainEvent));
        }

        /// <summary>清空当前事件日志。</summary>
        public void Clear()
        {
            _entries.Clear();
        }
    }
}
