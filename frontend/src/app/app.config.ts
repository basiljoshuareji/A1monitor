import { provideHttpClient, withFetch } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The application's providers: global error listeners and the HTTP client (fetch based).
/// </summary>
/// <remarks>
/// The app is zoneless, so every piece of state is a signal. There is no router: the three tabs
/// (Live, Simulation, Settings) are switched inside the shell.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
export const appConfig: ApplicationConfig = {
  providers: [provideBrowserGlobalErrorListeners(), provideHttpClient(withFetch())],
};
