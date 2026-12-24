Status: ready-for-agent
Blocked by: 02

# 09 Redis 性能监测

## 交付内容

使用隔离 Redis，开发者能从票据缓存等实际操作定位单条命令延迟和连接问题。仅在缓存组件能判定业务命中语义时提供命中统计。

[规格](../spec.md)用户故事 5、11、26、28。对应[验收标准](../../../docs/framework/observability/acceptance.md) A04、A06。

## 验收条件

- [ ] Integration Test　验证真实读写、过期和删除命令的类型、耗时、结果和父操作。无重复命令统计，未启用 Redis 的宿主不因监测提前连接。
- [ ] Integration Test　对已知的命中与未命中样本核对计数，普通命令成功不推算成缓存命中。连接失败和命令超时分别可查，恢复后能观察新操作。
- [ ] Integration Test　使用带标记的键、票据和内容，三类遥测不含完整命令参数、缓存键值或凭据。缓存有效期和业务失败行为不变。

## Comments
