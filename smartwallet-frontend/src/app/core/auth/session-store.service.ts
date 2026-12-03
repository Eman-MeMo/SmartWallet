import { Injectable, signal } from '@angular/core';
@Injectable({providedIn:'root'})
export class SessionStore {
 readonly userId = signal<string | null>(null);
 setUser(id: string): void { this.userId.set(id); }
 clear(): void { this.userId.set(null); }
}
