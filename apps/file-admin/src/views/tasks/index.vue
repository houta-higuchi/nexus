<script setup lang="ts">
import { fileFailure } from '#/api/file/errors';
import type { FileTask } from '#/api/file/tasks';
import { ref } from 'vue';
import { Alert, Button, Popconfirm, Progress, Tag } from 'ant-design-vue';
import { getFailures } from '#/api/file/batch';
import { controlTask, listTasks } from '#/api/file/tasks';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useModal } from '#/hooks';
import { useFileGrid } from '#/hooks/file-grid';
import { timeText } from '#/views/explorer/config/display';
import { actions, colors, columns, detailModal, failures, search, statuses, types } from './config';

const { Grid, read, error, busy, act } = useFileGrid(columns, listTasks, search);

const selected = ref<FileTask>();
const [DetailModal, detailModalApi] = useModal<FileTask>(detailModal, {
  onOpened(scope) { selected.value = scope.getData(); },
  onClosed() { selected.value = undefined; },
});
const { Grid: Failures, read: readFailures, error: failureError } = useFileGrid(failures, async ({ page }) => {
  const result = await getFailures(selected.value!.id, page);
  return { ...result, items: result.items.map(item => ({ ...item, id: item.fileId + item.ruleId })) };
});
</script>

<template>
  <ManagementPage title="后台任务" description="查看系统处理进度。上传提交失败时，请在传输列表修正后重新提交。"
    :busy="busy" :error="error" @read="read">
    <template #actions><RouterLink to="/transfers">传输列表 →</RouterLink></template>
    <Grid>
      <template #type="{ row }">
        <strong>{{ actions[row.operation ?? ''] || types[row.type] || row.type }}</strong>
        <div class="text-muted-foreground text-xs">{{ row.id.slice(0, 8) }}…{{ row.id.slice(-6) }}</div>
      </template>
      <template #status="{ row }"><Tag :color="colors[row.status]">{{ statuses[row.status] || row.status }}</Tag></template>
      <template #progress="{ row }">
        <div v-if="row.total" class="flex items-center gap-3">
          <Progress class="max-w-24" size="small" :percent="Math.round(100 * row.processed / row.total)"
            :show-info="false" :status="row.failed ? 'exception' : undefined" />
          <span>{{ row.processed }} / {{ row.total }}</span>
        </div>
        <span v-else>{{ row.processed.toLocaleString() }}</span>
      </template>
      <template #actions="{ row }">
        <Button type="link" :disabled="busy" @click="detailModalApi.open(row)">详情</Button>
        <Button v-if="row.canRetry" type="link" :disabled="busy" @click="act(() => controlTask(row.id, 'retry'))">重试</Button>
        <Button v-if="row.canPause" type="link" :disabled="busy" @click="act(() => controlTask(row.id, 'pause'))">暂停</Button>
        <Button v-if="row.status === 'Paused'" type="link" :disabled="busy" @click="act(() => controlTask(row.id, 'resume'))">恢复</Button>
        <Popconfirm v-if="row.canCancel" title="取消后保留已提交批次，确定停止后续处理？" ok-text="确认取消"
          @confirm="act(() => controlTask(row.id, 'cancel'))">
          <Button type="link" danger :disabled="busy">取消</Button>
        </Popconfirm>
      </template>
    </Grid>
    <DetailModal>
      <div v-if="selected" class="space-y-3">
        <div>{{ types[selected.type] }} · {{ selected.id }}</div>
        <div>创建于 {{ timeText(selected.creationTime) }}　{{ selected.finishedAt ? '结束于 ' + timeText(selected.finishedAt) : statuses[selected.status] }}</div>
        <Alert v-if="selected.lastError" type="warning" :message="fileFailure(selected.lastError)" />
        <p v-if="selected.type === 'UploadMerge'">提交失败请到传输列表处理。</p>
        <p v-else-if="selected.status === 'Pending' && selected.retryCount">任务已重新排队，临时故障将自动重试。</p>
        <h3>异常明细 · 请先修正业务冲突再重试</h3>
        <Button v-if="failureError" @click="readFailures">重试读取</Button>
        <Failures v-show="!failureError" />
        <Alert v-if="failureError" type="error" :message="failureError" />
      </div>
    </DetailModal>
  </ManagementPage>
</template>
