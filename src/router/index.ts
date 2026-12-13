import { createRouter, createWebHashHistory } from 'vue-router'
import MainLayout from '../layouts/MainLayout.vue'
import HomeView from '../views/HomeView.vue'

const VupList = () => import('../components/VupList.vue')
const RecommendView = () => import('../views/RecommendView.vue')
const AdminView = () => import('../views/AdminView.vue')

const router = createRouter({
  history: createWebHashHistory(import.meta.env.BASE_URL),
  routes: [
    {
      path: '/admin',
      name: 'admin',
      component: AdminView
    },
    {
      path: '/',
      component: MainLayout,
      children: [
        {
          path: '',
          name: 'home',
          component: HomeView
        },
        {
          path: 'vup-list', // 保留旧的 VUP 列表路由作为备用，或者给 HomeView 内部使用
          name: 'vup-list',
          component: VupList
        },
        {
          path: 'recommend',
          name: 'recommend',
          component: RecommendView
        },
        {
          path: 'vup/:uid',
          children: [
            {
              path: '',
              name: 'streamer-danmaku',
              component: HomeView
            },
            {
              path: 'songs',
              name: 'streamer-songs',
              component: HomeView
            }
          ]
        }
      ]
    }
  ]
})

export default router
