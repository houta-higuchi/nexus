"""HTTP 验收的查询适配层。输入为同一服务和筛选条件下各实例的窗口增量。"""
from dataclasses import dataclass

BOUNDS = (.005, .01, .025, .05, .1, .25, .5, 1, 2, 5, 10, 30, 60)


@dataclass(frozen=True)
class Replica:
    window: tuple[int, int]  # 起止时间戳，秒
    unit: str
    buckets: dict[float, int]  # 各有限上界内的累计请求数，包括该上界
    requests: int
    duration_sum: float
    errors: int
    route: str = ""


def summarize(replicas: list[Replica], *, business_only=False):
    if business_only:
        replicas = [r for r in replicas if r.route not in ("static", "probe")]
    if not replicas:
        raise ValueError("缺少实例样本")
    start, end = replicas[0].window
    for replica in replicas:
        if replica.window != (start, end) or end <= start or replica.unit != "s" or tuple(sorted(replica.buckets)) != BOUNDS:
            raise ValueError("必须使用相同窗口、秒和统一显式桶")
        values = [0, *(replica.buckets[bound] for bound in BOUNDS), replica.requests]
        if sorted(values) != values or not 0 <= replica.errors <= replica.requests:
            raise ValueError("桶累计值或错误数与请求数不符")
    count = sum(r.requests for r in replicas)
    if not count:
        raise ValueError("无请求样本")
    buckets = {bound: sum(r.buckets[bound] for r in replicas) for bound in BOUNDS}

    def percentile(p):
        rank = count * p / 100
        left, previous = 0, 0
        for bound, cumulative in buckets.items():
            if cumulative >= rank:
                return left + (bound - left) * (rank - previous) / (cumulative - previous)
            left, previous = bound, cumulative
        return None  # +Inf 桶内没有可供插值的上界

    return {"requests": count, "buckets": buckets, "qps": count / (end - start),
            "mean": sum(r.duration_sum for r in replicas) / count,
            "error_rate": sum(r.errors for r in replicas) / count,
            **{f"p{p}": percentile(p) for p in (50, 90, 95, 99)}}
