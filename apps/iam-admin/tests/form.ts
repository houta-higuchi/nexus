import { createApp } from 'vue';

import { initPreferences } from '@vben/preferences';
import { unmountGlobalLoading } from '@vben/utils';
import '@vben/styles';
import '@vben/styles/antd';

import { initComponentAdapter } from '#/adapter/component';
import { initSetupVbenForm } from '#/adapter/form';
import { setupI18n } from '#/locales';

import FormHost from './FormHost.vue';

await initPreferences({ namespace: 'form-contract' });
await initComponentAdapter();
await initSetupVbenForm();

const app = createApp(FormHost);
await setupI18n(app);
app.mount('#app');
unmountGlobalLoading();
