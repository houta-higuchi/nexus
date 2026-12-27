import { defineStore } from 'pinia';
import { computed, onScopeDispose, ref } from 'vue';

export const useViewport = defineStore('viewport', () => {
  const screen = window.visualViewport;
  const width = ref(window.innerWidth);
  const height = ref(0);
  const top = ref(0);
  const mobile = computed(() => width.value <= 760);
  const style = computed(() => ({ height: height.value + 'px', top: top.value + 'px' }));

  function measure() {
    width.value = window.innerWidth;
    height.value = screen?.height ?? window.innerHeight;
    top.value = screen?.offsetTop ?? 0;
  }
  measure();
  window.addEventListener('resize', measure);
  screen?.addEventListener('resize', measure);
  screen?.addEventListener('scroll', measure);
  onScopeDispose(() => {
    window.removeEventListener('resize', measure);
    screen?.removeEventListener('resize', measure);
    screen?.removeEventListener('scroll', measure);
  });
  return { width, height, mobile, style };
});
