import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient } from '@angular/common/http';
import { AppComponent } from './app/app.component';

// Startet die Angular-App und stellt den HTTP-Client für API-Aufrufe bereit.
bootstrapApplication(AppComponent, { providers: [provideHttpClient()] })
  .catch((error: unknown) => console.error(error));
