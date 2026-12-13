<template>
  <router-link to="/" replace class="nav-logo" aria-label="返回 VUP 弹幕站首页">
    <img src="/vite.svg" class="logo-avatar" alt="VUP 弹幕站" />
    <span class="logo-text">VUP 弹幕站</span>
  </router-link>
</template>

<style scoped>
.nav-logo {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  flex-shrink: 0;
  padding: 4px 6px 4px 0;
  text-decoration: none;
}

.logo-avatar {
  width: 30px;
  height: 30px;
  border-radius: 50%;
  object-fit: cover;
  flex-shrink: 0;
}

.logo-text {
  color: var(--fg, var(--dm-on-media-1));
  font-weight: 700;
  font-size: 15px;
  letter-spacing: 0.02em;
  white-space: nowrap;
}

@media (max-width: 767px) {
  .logo-text {
    display: none;
  }
}
</style>
