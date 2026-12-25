<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { Alert, Button, Result, Spin, Tag } from 'ant-design-vue';
import { Page } from '../../../vendor/vben/page';
import { signOut } from '../../api';
import { type Action, type Config, type Directory, changeModels, getModels } from '../../models';
import { actions, fields, modes, pricing, priorities, purposes } from './config/options';

const data = ref<Directory>();
const config = ref<Config>();
const busy = ref(false);
const error = ref('');
const notice = ref('');
const saved = computed(() => !!data.value?.draft && JSON.stringify(config.value) === JSON.stringify(data.value.draft));
const models = computed(() => [...new Set(data.value?.targets.map(t => t.model))]);
type Route = Config['routes'][number];
function label(route: Route) {
  return typeof route.selection === 'string' ? modes[route.selection] : route.selection.model;
}

function denied() {
  data.value = config.value = undefined;
  error.value = '无权访问 AI Admin';
}

async function load() {
  busy.value = true;
  notice.value = '';
  try {
    const snapshot = await getModels();
    if (snapshot === 401) return location.replace('/bff/login');
    if (snapshot === 403) return denied();
    data.value = snapshot;
    config.value = structuredClone(snapshot.draft ?? snapshot.config);
    error.value = '';
  } catch {
    error.value = '读取失败，请刷新核对最新配置';
  } finally {
    busy.value = false;
  }
}

async function change(action: Action, extra?: { version?: number; deployment?: string }) {
  if (busy.value || !data.value) return;
  busy.value = true;
  notice.value = '';
  try {
    const status = await changeModels({
      action, revision: data.value.revision, config: action === 'save' ? config.value : undefined, ...extra,
    });
    if (status === 401) return location.replace('/bff/login');
    if (status === 403) return denied();
    if (status === 200) return await load();
    notice.value = status === 409 ? '版本已变化或能力测试失败，请刷新核对' : '请检查主备、重复路由、配额和自动推理路由';
  } catch {
    notice.value = '操作结果未知，请刷新核对';
  } finally {
    busy.value = false;
  }
}

async function logout() {
  denied();
  try {
    await signOut();
    location.replace('/bff/login');
  } catch { error.value = '退出失败，请重试'; }
}
onMounted(load);
</script>

<template>
  <header>
    <strong>Nexus · AI Admin</strong>
    <a href="/">能力目录</a>
    <Button :disabled="busy" @click="logout">退出登录</Button>
  </header>
  <main class="models">
    <Result v-if="error" status="warning" :title="error">
      <template #extra><Button :disabled="busy" @click="load">重试</Button></template>
    </Result>
    <Spin v-else-if="!data || !config" />
    <Page v-else header-class="intro" content-class="content">
      <template #title>模型管理</template>
      <div class="actions">
        <Tag color="green">当前生效版本 {{ data.active }}</Tag>
        <Tag v-if="saved">{{ data.tested ? '能力测试通过' : '草稿待测试' }}</Tag>
        <Button :disabled="busy" @click="load">刷新配置与用量</Button>
      </div>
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
          <p>单次会话调用预留 32,000 Token。发布与回滚均保留已用额度。</p>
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
                @click="change('enable', { deployment: target.id })">恢复 {{ target.id }}</Button>
              <Button v-else danger :disabled="busy" @click="change('disable', { deployment: target.id })">停用 {{ target.id }}</Button>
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
      <Alert v-if="notice" type="warning" :message="notice" />
      <nav>
        <Button :disabled="busy || saved" @click="change('save')">保存草稿</Button>
        <Button :disabled="busy || !saved" @click="change('test')">测试能力</Button>
        <Button type="primary" :disabled="busy || !saved || !data.tested" @click="change('publish')">发布配置</Button>
      </nav>
      <article>
        <h2>版本与审计</h2>
        <div class="actions">
          <template v-for="(_, i) in data.versions" :key="i">
            <Button v-if="data.active !== i + 1" :disabled="busy" @click="change('rollback', { version: i + 1 })">
              回滚至版本 {{ i + 1 }}
            </Button>
          </template>
        </div>
        <ol><li v-for="entry in [...data.history].reverse()" :key="entry.revision">
          #{{ entry.revision }} · {{ entry.actor }} · {{ actions[entry.action] }} · 版本 {{ entry.active }}
          {{ entry.deployment }} · {{ new Date(entry.at).toLocaleString('zh-CN') }}
        </li></ol>
      </article>
      <article>
        <h2>每次调用用量</h2>
        <p v-if="!data.usage.length">暂无调用</p>
        <section v-for="call in [...data.usage].reverse()" :key="call.id">
          <strong>{{ call.deployment }} · {{ call.revision }} · {{ call.price?.revision ?? '无价格' }}</strong>
          <p>{{ call.provider }} / {{ call.model }} · {{ call.purpose }} · {{ call.outcome }}
            · 等待 {{ call.queueMs }} ms · 耗时 {{ call.durationMs ?? '—' }} ms</p>
          <p>输入 {{ call.usage?.inputTokens ?? '未知' }} · 输出 {{ call.usage?.outputTokens ?? '未知' }}
            · {{ call.costSource === 'estimated' ? '估算' : call.costSource === 'actual' ? '实际' : '未知' }}
            {{ call.costMicros ?? '—' }}（百万分之一）</p>
          <small>Run {{ call.runId }} · 轮次 {{ call.turn }} · 尝试 {{ call.attempt }} · {{ call.id }}</small>
        </section>
      </article>
    </Page>
  </main>
</template>

<style scoped>
fieldset { min-width: 0; padding: 0; margin: 16px 0; border: none; }
section { margin-top: 16px; padding-top: 12px; border-top: 1px solid hsl(var(--border)); }
.row { display: flex; gap: 12px; flex-wrap: wrap; align-items: end; margin-bottom: 16px; }
label { display: grid; flex: 1 1 120px; min-width: 0; gap: 4px; }
select, input { width: 100%; min-width: 0; height: 34px; border: 1px solid hsl(var(--border)); border-radius: 6px; padding: 4px; }
p, small { color: hsl(var(--muted-foreground)); margin: 6px 0 12px; }
</style>
