import type { VxeTableGridColumns, VxeTableGridOptions } from '#/adapter/vxe-table';
import type { Page } from '#/api/file';
import type { FormConfig } from './form';

import { computed, ref, shallowRef } from 'vue';
import { message } from 'ant-design-vue';
import { useVbenVxeGrid } from '#/adapter/vxe-table';

export type Column<T extends object> = NonNullable<VxeTableGridColumns<T>>[number] & { field?: keyof T };
export interface Paging { page: number; pageSize: number }

export function useFileGrid<T extends object>(
  columns: Column<T>[],
  load: (paging: Paging, filters: Record<string, string>) => Promise<Page<T>>,
  formOptions?: FormConfig,
  keyField = 'id',
  totalSlot?: string,
) {
  const error = ref('');
  const saving = ref(false);
  const currentPage = shallowRef<Page<T>>();
  let sequence = 0;
  const results = new WeakMap<object, Page<T>>();
  const [Grid, api] = useVbenVxeGrid<T>({
    formOptions,
    gridClass: 'before:pointer-events-none',
    gridOptions: {
      columns, align: 'left', size: 'medium',
      rowConfig: { keyField },
      pagerConfig: { pageSize: 20, slots: totalSlot ? { total: totalSlot } : undefined, layouts: ['Total', 'PrevPage', 'Number', 'NextPage'] },
      proxyConfig: {
        ajax: {
          // 在 beforeQuery 等待网络，让新查询可抢先完成。
          async beforeQuery(params, options?: { refresh?: boolean }) {
            const current = ++sequence;
            const filters = formOptions ? api.formApi.getLatestSubmissionValues() : {};
            const { pageSize } = params.page;
            let page = params.page.currentPage;
            api.setLoading(true);
            error.value = '';
            try {
              while (current === sequence) {
                const result = await load({ page, pageSize }, filters);
                if (current !== sequence) return false;
                const last = Math.max(1, Math.ceil(result.total / pageSize));
                if (page > last) {
                  page = last;
                  await api.grid.setCurrentPage(page);
                  continue;
                }
                currentPage.value = result;
                results.set(params, result);
                return true;
              }
              return false;
            } catch (e) {
              if (current !== sequence) return false;
              currentPage.value = undefined;
              api.grid.loadData([]);
              error.value = options?.refresh ? '操作已成功，列表刷新失败。' : (e as Error).message;
              return false;
            } finally {
              if (current === sequence) api.setLoading(false);
            }
          },
          query: async params => results.get(params)!,
        },
      },
    } satisfies VxeTableGridOptions<T>,
  });
  const loading = api.useStore(state => state.gridOptions?.loading);
  const busy = computed(() => saving.value || !!loading.value);
  function refresh(created = false) {
    return created ? api.reload({ refresh: true }) : api.query({ refresh: true });
  }
  async function act(write: () => Promise<unknown>) {
    if (busy.value) return;
    saving.value = true;
    try {
      await write();
      await refresh();
    } catch (e) {
      message.error((e as Error).message);
    } finally {
      saving.value = false;
    }
  }
  return { Grid, busy, error, act, refresh, currentPage, read: () => api.query() };
}
