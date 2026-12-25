<script setup lang="ts">
import { computed } from 'vue';
import { Button } from 'ant-design-vue';
import type { Config, Directory } from '../../models';
import { fields, modes, pricing, priorities, purposes } from './config/options';

const config = defineModel<Config>({ required: true });
const props = defineProps<{ busy: boolean; data: Directory }>();
const emit = defineEmits<{ change: [action: 'enable' | 'disable', extra: { deployment: string }] }>();
const models = computed(() => [...new Set(props.data.targets.map(t => t.model))]);
function label(route: Config['routes'][number]) {
  return typeof route.selection === 'string' ? modes[route.selection] : route.selection.model;
}
</script>

<template>
  <fieldset :disabled="busy">
    <article>
      <h2>用途路由</h2>
      <p>主用和备用都要满足数据策略。个人会话仅使用允许受限资料的专用部署。</p>
      <div v-for="(route, i) in config.routes" :key="i" class="row">
        <label>用途<select v-model="route.purpose">
          <option v-for="(name, key) in purposes" :key :value="key">{{ name }}</option>
        </select></label>
        <label>模型选择<select v-model="route.selection">
          <option v-for="(name, key) in modes" :key :value="key">{{ name }}</option>
          <option v-for="model in models" :key="model" :value="{ model }">{{ model }}</option>
        </select></label>
        <label>主用<select v-model="route.deployments[0]" :aria-label="label(route) + ' · 主用'">
          <option v-for="t in data.targets" :key="t.id" :value="t.id">{{ t.provider }} / {{ t.model }} / {{ t.id }}</option>
        </select></label>
        <label>备用<select :value="route.deployments[1] ?? ''" :aria-label="label(route) + ' · 备用'"
          @change="route.deployments.splice(1, 1, ...[($event.target as HTMLSelectElement).value].filter(Boolean))">
          <option value="">无</option>
          <option v-for="t in data.targets" :key="t.id" :value="t.id">{{ t.provider }} / {{ t.model }} / {{ t.id }}</option>
        </select></label>
        <label>优先级<select v-model="route.priority">
          <option v-for="(name, key) in priorities" :key :value="key">{{ name }}</option>
        </select></label>
        <Button :disabled="busy" @click="config.routes.splice(i, 1)">移除路由</Button>
      </div>
      <Button :disabled="busy" @click="config.routes.push({
        purpose: 'summary', selection: 'auto', deployments: [data.targets[0]!.id], priority: 'index',
      })">增加路由</Button>
    </article>
    <article>
      <h2>资源池</h2>
      <p>合成对话按输入字节加最多 24,576 字节输出预留，最低预留 32,000。发布与回滚均保留已用额度。</p>
      <div v-for="pool in config.pools" :key="pool.id" class="row">
        <strong>{{ pool.id }}</strong>
        <label v-for="(name, key) in fields" :key>{{ name }}
          <input v-model.number="pool[key]" type="number" min="0" :aria-label="pool.id + ' · ' + name">
        </label>
      </div>
    </article>
    <article>
      <h2>部署与计价</h2>
      <p>单价按每 Token 的百万分之一货币单位填写。停用立即生效，回滚不会恢复停用的部署。</p>
      <section v-for="target in data.targets" :key="target.id">
        <div class="summary">
          <strong>{{ target.provider }} / {{ target.model }} / {{ target.id }}</strong>
          <Button v-if="data.disabled.includes(target.id)" :disabled="busy"
            @click="emit('change', 'enable', { deployment: target.id })">恢复 {{ target.id }}</Button>
          <Button v-else danger :disabled="busy" @click="emit('change', 'disable', { deployment: target.id })">停用 {{ target.id }}</Button>
        </div>
        <p>{{ target.zone }} · {{ target.levels.join('、') }} · {{ target.capabilities.join('、') }}</p>
        <div v-for="d in config.deployments.filter(d => d.id === target.id)" :key="d.id" class="row">
          <label>资源池<select v-model="d.pool">
            <option v-for="pool in config.pools" :key="pool.id">{{ pool.id }}</option>
          </select></label>
          <label v-for="(name, key) in pricing" :key>{{ name }}
            <input v-model.number="d[key]" type="number" min="0" :aria-label="d.id + ' · ' + name">
          </label>
        </div>
      </section>
    </article>
  </fieldset>
</template>

<style scoped>
fieldset { min-width: 0; padding: 0; margin: 16px 0; border: none; }
section { margin-top: 16px; padding-top: 12px; border-top: 1px solid hsl(var(--border)); }
.row { display: flex; gap: 12px; flex-wrap: wrap; align-items: end; margin-bottom: 16px; }
label { display: grid; flex: 1 1 120px; min-width: 0; gap: 4px; }
select, input { width: 100%; min-width: 0; height: 34px; border: 1px solid hsl(var(--border)); border-radius: 6px; padding: 4px; }
p, small { color: hsl(var(--muted-foreground)); margin: 6px 0 12px; }
</style>
