import { createApp } from 'vue';
import '../vendor/vben/default.css';
import Tools from './views/tools/index.vue';

import Assistants from './views/assistants/index.vue';

import Skills from './views/skills/index.vue';

const view = new URLSearchParams(location.search).get('view');
createApp(view === 'assistants' ? Assistants : view === 'skills' ? Skills : Tools).mount('#app');
