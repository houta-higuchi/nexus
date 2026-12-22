import { createApp } from 'vue';

import App from './App.vue';
import Profile from './Profile.vue';
import './style.css';

createApp(location.pathname === '/profile' ? Profile : App).mount('#app');
