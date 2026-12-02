#nullable enable

namespace BluffHouse.Core
{
    /// <summary>领域事件接收接口，Core 层通过该接口对外发布状态变更与诊断信息。</summary>
    public interface IEventSink
    {
        /// <summary>发布一条领域事件。</summary>
        /// <param name="domainEvent">领域事件实例。</param>
        void Publish(DomainEvent domainEvent);
    }
}
