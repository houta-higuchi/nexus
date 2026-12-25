<script setup lang="ts">
import { computed, ref } from 'vue';
import { Alert, Button } from 'ant-design-vue';
import { listServices, previewService, registerOperation, type Operation } from '../../api';

defineProps<{ disabled: boolean }>();
const emit = defineEmits<{ registered: [] }>();
const busy = ref(false);
const error = ref('');
const services = ref<string[]>();
const service = ref('');
const operations = ref<Operation[]>([]);
const id = ref('');
const selected = computed(() => operations.value.find(op => op.operationId === id.value));
const fields = ref<string[]>([]);
const credential = ref('');
const count = ref<number>();
const version = ref('');

async function run(action: () => Promise<void>) {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  try {
    await action();
  } catch (cause) {
    error.value = cause instanceof Error ? cause.message : '请求失败，请刷新目录核对。';
  } finally {
    busy.value = false;
  }
}

function toggle() {
  if (services.value) {
    services.value = undefined;
    service.value = '';
    operations.value = [];
    id.value = '';
    error.value = '';
  } else {
    run(async () => { services.value = await listServices(); });
  }
}

function preview() {
  id.value = '';
  operations.value = [];
  if (service.value) run(async () => { operations.value = await previewService(service.value); });
}

function reset() {
  fields.value = [];
  credential.value = '';
  count.value = selected.value?.minimum;
  version.value = '';
}

function register() {
  const op = selected.value;
  if (!op?.available || !count.value || !fields.value.length) return;
  const selection = {
    operationId: op.operationId, schema: op.schema, version: version.value,
    count: count.value, credential: credential.value, fields: fields.value,
  };
  run(async () => {
    await registerOperation(service.value, selection);
    emit('registered');
  });
}
</script>

<template>
  <Button :disabled="busy || disabled" @click="toggle">{{ services ? '收起导入' : '导入 HTTP 工具' }}</Button>
  <Alert v-if="error" type="warning" :message="error" />
  <p v-if="services && !services.length">当前未配置受信服务。</p>
  <form v-else-if="services" @submit.prevent="register">
    <fieldset :disabled="busy || disabled">
      <legend>从 OpenAPI 选择只读查询</legend>
      <label>受信服务
        <select v-model="service" required @change="preview">
          <option value="">请选择</option>
          <option v-for="item of services" :key="item">{{ item }}</option>
        </select>
      </label>
      <Button :disabled="!service || busy || disabled" @click="preview">重新读取接口</Button>
      <label v-if="operations.length">只读操作
        <select v-model="id" required @change="reset">
          <option value="">请选择</option>
          <option v-for="op of operations" :key="op.operationId" :value="op.operationId">GET · {{ op.operationId }}</option>
        </select>
      </label>
      <p v-if="selected?.changedVersions.length" role="status">
        接口与版本 {{ selected.changedVersions.join('、') }} 有差异，已登记版本保持不变。
      </p>
      <p v-if="selected && !selected.available">接口不兼容或已移除，暂不可导入。</p>
      <template v-if="selected?.available">
        <p>设备编号 code 映射到 {{ selected.resource }}。模型无法更改条数或凭据。</p>
        <label>版本号 <input v-model="version" required pattern="[A-Za-z0-9_.\-]{1,32}"></label>
        <label>默认条数（{{ selected.limit }}）
          <input v-model.number="count" type="number" :min="selected.minimum" :max="selected.maximum" required>
        </label>
        <label>凭据引用
          <select v-model="credential" required>
            <option value="">请选择</option>
            <option v-for="key of selected.credentials" :key="key">{{ key }}</option>
          </select>
        </label>
        <p>返回字段（选 1 至 8 项）</p>
        <label v-for="field of selected.fields" :key="field">
          <input v-model="fields" type="checkbox" :value="field"> {{ field }}
        </label>
        <Button type="primary" html-type="submit" :disabled="!fields.length || fields.length > 8 || busy || disabled">
          登记所选操作
        </Button>
      </template>
    </fieldset>
  </form>
</template>

<style scoped>
fieldset { min-width: 0; padding: 16px; margin: 12px 0; border: 1px solid hsl(var(--border)); border-radius: 8px; overflow-wrap: anywhere; }
label { display: inline-block; max-width: 100%; margin: 6px 12px 6px 0; }
select, input { max-width: 100%; padding: 6px; border: 1px solid hsl(var(--border)); border-radius: 4px; }
</style>
