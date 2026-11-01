import { mergeApplicationConfig, ApplicationConfig } from '@angular/core';
import { provideServerRendering, withRoutes } from '@angular/ssr';
import { appConfig } from './app.config';
import { serverRoutes } from './app.routes.server';
import { API_ROOT } from './core/api';
const serverConfig: ApplicationConfig = {
  providers: [
    provideServerRendering(withRoutes(serverRoutes)),
    {
      provide: API_ROOT,
      useFactory: () =>
        (process.env['TICKETFLOW_API_ORIGIN'] || 'http://127.0.0.1:5057') + '/api/v1',
    },
  ],
};
export const config = mergeApplicationConfig(appConfig, serverConfig);
