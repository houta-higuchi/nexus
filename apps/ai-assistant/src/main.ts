import { createPinia } from 'pinia';
import { createApp } from 'vue';
import { createRouter, createWebHistory, RouterView } from 'vue-router';
import App from './App.vue';
import './style.css';

const router = createRouter({
  history: createWebHistory(),
  routes: [{ path: '/', component: App }],
});

createApp(RouterView).use(createPinia()).use(router).mount('#app');
