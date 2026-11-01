import { RenderMode, ServerRoute } from '@angular/ssr';
export const serverRoutes: ServerRoute[] = [
  { path: 'styleguide', renderMode: RenderMode.Prerender },
  { path: '', renderMode: RenderMode.Server },
  { path: 'events/:id', renderMode: RenderMode.Server },
  { path: '**', renderMode: RenderMode.Client },
];
