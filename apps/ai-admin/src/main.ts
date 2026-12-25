import { createApp } from 'vue';
import '../vendor/vben/default.css';
import Tools from './views/tools/index.vue';

import Assistants from './views/assistants/index.vue';

createApp(new URLSearchParams(location.search).get('view') === 'assistants' ? Assistants : Tools).mount('#app');
