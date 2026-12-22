<script setup lang="ts">
import { computed, ref } from 'vue';

const props = defineProps<{
  apps: { code: string; name: string; home: string; icon?: string }[];
}>();
const search = ref('');
const matches = computed(() => props.apps.filter(app =>
  app.name.toLowerCase().includes(search.value.trim().toLowerCase())));
</script>

<template>
  <main>
    <header>
      <strong>NEXUS</strong>
      <h1>全部应用</h1>
      <a href="/profile">个人中心</a>
    </header>
    <section>
      <p v-if="!apps.length">暂无可用应用，请联系管理员开通访问权限。</p>
      <template v-else>
        <input v-model="search" type="search" aria-label="搜索应用" placeholder="按名称搜索应用" />
        <nav aria-label="可用应用">
          <a v-for="app in matches" :key="app.code" :href="app.home" target="_blank" rel="noopener noreferrer">
            <img v-if="app.icon" :src="app.icon" referrerpolicy="no-referrer" width="32" height="32" alt="" />
            {{ app.name }}
          </a>
        </nav>
        <p v-if="!matches.length" role="status">没有匹配的应用</p>
      </template>
    </section>
  </main>
</template>

<style scoped>
main { grid-template-columns: 1fr 2fr }
header { gap: 36px }
header a { color: white }
nav { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(160px, 100%), 1fr)); gap: 12px }
nav a { display: flex; align-items: center; gap: 10px; padding: 20px; border-radius: 12px;
  background: #edf3fb; color: #143c70; font-weight: 600; text-decoration: none; overflow-wrap: anywhere }
nav a:hover, nav a:focus-visible { background: #d5e6fb }
nav a::after { content: '↗'; margin-left: auto }
@media(max-width: 720px) { main { grid-template-columns: minmax(0,1fr) } }
</style>
