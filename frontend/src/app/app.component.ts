import {Component, ElementRef, ViewChild} from '@angular/core';
import {HttpClient, HttpErrorResponse, HttpHeaders} from '@angular/common/http';
import {CommonModule} from '@angular/common';
import {FormsModule, NgForm, NgModel} from '@angular/forms';
import {firstValueFrom} from 'rxjs';
import {UserProfileComponent} from './user-profile.component';
import {DocumentPropertiesComponent} from './document-properties.component';

// Diese Typen beschreiben die Daten, die die Oberfläche vom Backend bekommt.
interface DocumentItem {
    id: number;
    name: string;
    description: string;
    fileName: string;
    sizeBytes?: number | null;
    containingFolder: number | null;
}

interface FolderItem {
    id: number;
    name: string;
    description: string;
    containingFolder: number | null;
}

interface TokenResponse {
    token: string;
}

interface UserProfile {
    firstName: string;
    lastName: string;
}

const maxUploadBytes = 15 * 1024 * 1024;
const allowedUploadExtensions = new Set(['.pdf', '.docx', '.xlsx', '.pptx', '.txt']);

type Screen = 'login' | 'register' | 'documents' | 'document-detail' | 'profile';

@Component({
    selector: 'app-root',
    standalone: true,
    imports: [CommonModule, FormsModule, UserProfileComponent, DocumentPropertiesComponent],
    templateUrl: './app.component.html'
})
export class AppComponent {
    @ViewChild('folderDialog', {static: true}) private folderDialog!: ElementRef<HTMLDialogElement>;
    @ViewChild('documentDialog', {static: true}) private documentDialog!: ElementRef<HTMLDialogElement>;
    @ViewChild('documentFileInput') private documentFileInput?: ElementRef<HTMLInputElement>;
    // Alle Backend-Aufrufe beginnen mit /api; Proxy oder Nginx leiten sie weiter.
    private readonly apiUrl = '/api';
    private token = '';
    screen: Screen = 'login';
    username = '';
    password = '';
    firstName = '';
    lastName = '';
    email = '';
    error = '';
    authBusy = false;
    documents: DocumentItem[] = [];
    searchResults: DocumentItem[] | null = null;
    searchBusy = false;
    searchError = '';
    selectedDocument: DocumentItem | null = null;
    detailBusy = false;
    folders: FolderItem[] = [];
    currentFolderId: number | null = null;
    editingFolderId: number | null = null;
    folderName = '';
    folderDescription = '';
    folderBusy = false;
    editingDocument: DocumentItem | null = null;
    documentName = '';
    documentDescription = '';
    selectedFile: File | null = null;
    uploadFolderId: number | null = null;
    documentBusy = false;
    profile: UserProfile | null = null;
    searchTerm = '';
    private searchRequestId = 0;

    constructor(private readonly http: HttpClient) {
    }

    // Getter berechnen, welche Elemente im aktuell geöffneten Ordner angezeigt werden.
    get filteredDocuments(): DocumentItem[] {
        const documents = this.searchTerm.trim() ? this.searchResults ?? [] : this.documents;
        return documents.filter((document) => document.containingFolder === this.currentFolderId);
    }

    async searchDocuments(searchTerm: string): Promise<void> {
        this.searchTerm = searchTerm;
        const requestId = ++this.searchRequestId;
        const term = searchTerm.trim();
        this.searchResults = null;
        this.searchError = '';

        if (!term) {
            this.searchBusy = false;
            return;
        }

        this.searchBusy = true;
        await new Promise((resolve) => setTimeout(resolve, 250));
        if (requestId !== this.searchRequestId) return;

        try {
            const options = {
                headers: new HttpHeaders({Authorization: `Bearer ${this.token}`}),
                params: {term}
            };
            const results = await firstValueFrom(this.http.get<DocumentItem[]>(
                `${this.apiUrl}/documents/search`, options));
            if (requestId === this.searchRequestId) this.searchResults = results;
        } catch {
            if (requestId === this.searchRequestId) this.searchError = 'Suche fehlgeschlagen.';
        } finally {
            if (requestId === this.searchRequestId) this.searchBusy = false;
        }
    }

    get visibleFolders(): FolderItem[] {
        return this.folders.filter((folder) => folder.containingFolder === this.currentFolderId);
    }

    get currentFolder(): FolderItem | undefined {
        return this.folders.find((folder) => folder.id === this.currentFolderId);
    }

    get selectedDocumentFolderName(): string {
        const folderId = this.selectedDocument?.containingFolder;
        if (folderId == null) return 'Hauptordner';
        return this.folders.find((folder) => folder.id === folderId)?.name ?? `Ordner #${folderId}`;
    }

    // Lädt Details für ein einzelnes Dokument und zeigt sie in der Detailansicht.
    async showDocumentDetails(id: number): Promise<void> {
        if (this.detailBusy || !this.token) return;
        this.selectedDocument = null;
        this.error = '';
        this.screen = 'document-detail';
        this.detailBusy = true;
        try {
            const document = await firstValueFrom(this.http.get<DocumentItem>(`${this.apiUrl}/documents/${id}`, {
                headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})
            }));
            if (this.screen === 'document-detail') this.selectedDocument = document;
        } catch (error) {
            if (this.screen === 'document-detail') {
                this.error = error instanceof HttpErrorResponse && error.status === 404
                    ? 'Dokument wurde nicht gefunden.'
                    : 'Dokumentdetails konnten nicht geladen werden.';
            }
        } finally {
            this.detailBusy = false;
        }
    }

    // Wechselt in einen Ordner; null steht für den Hauptordner.
    openFolder(id: number | null): void {
        this.currentFolderId = id;
        this.searchDocuments('');
        this.error = '';
        this.cancelFolderForm();
    }

    // Dasselbe Formular wird mit Ordnerdaten zum Bearbeiten und ohne Daten zum Erstellen geöffnet.
    showFolderForm(folder?: FolderItem): void {
        this.editingFolderId = folder?.id ?? null;
        this.folderName = folder?.name ?? '';
        this.folderDescription = folder?.description ?? '';
        this.error = '';
        this.folderDialog.nativeElement.showModal();
    }

    cancelFolderForm(): void {
        this.folderDialog.nativeElement.close();
        this.editingFolderId = null;
        this.folderName = '';
        this.folderDescription = '';
    }

    // Legt einen Ordner an oder speichert Änderungen am ausgewählten Ordner.
    async saveFolder(): Promise<void> {
        if (this.folderBusy || !this.folderName.trim() || !this.folderDescription.trim()) return;
        this.folderBusy = true;
        this.error = '';
        const id = this.editingFolderId;
        const folder = {
            name: this.folderName.trim(),
            description: this.folderDescription.trim(),
            containingFolder: this.currentFolderId
        };
        try {
            const options = {headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})};
            const saved = await firstValueFrom(id === null
                ? this.http.post<FolderItem>(`${this.apiUrl}/folders`, folder, options)
                : this.http.put<FolderItem>(`${this.apiUrl}/folders/${id}`, folder, options));
            this.folders = id === null
                ? [...this.folders, saved]
                : this.folders.map((item) => item.id === id ? saved : item);
            this.cancelFolderForm();
        } catch {
            this.error = 'Ordner konnte nicht gespeichert werden.';
        } finally {
            this.folderBusy = false;
        }
    }

    // Löscht den Ordner über die API und aktualisiert anschließend die Anzeige.
    async deleteFolder(folder: FolderItem): Promise<void> {
        if (this.folderBusy || !window.confirm(`Ordner "${folder.name}" mit allen Unterordnern und Dokumenten löschen?`)) return;
        this.folderBusy = true;
        this.error = '';
        try {
            await firstValueFrom(this.http.delete(`${this.apiUrl}/folders/${folder.id}`, {
                headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})
            }));
            this.cancelFolderForm();
            await this.loadContent();
        } catch {
            this.error = 'Ordner konnten nicht gelöscht oder neu geladen werden.';
        } finally {
            this.folderBusy = false;
        }
    }

    // Öffnet das Dokumentformular zum Erstellen oder Bearbeiten.
    showDocumentForm(document?: DocumentItem): void {
        this.editingDocument = document ?? null;
        this.documentName = document?.name ?? '';
        this.documentDescription = document?.description ?? '';
        this.selectedFile = null;
        this.uploadFolderId = document?.containingFolder ?? this.currentFolderId;
        if (!document && this.documentFileInput) this.documentFileInput.nativeElement.value = '';
        this.error = '';
        this.documentDialog.nativeElement.showModal();
    }

    selectDocumentFile(event: Event): void {
        const input = event.target as HTMLInputElement;
        const file = input.files?.[0] ?? null;
        this.error = '';

        if (file && file.size > maxUploadBytes) {
            input.value = '';
            this.selectedFile = null;
            this.error = 'Die Datei darf höchstens 15 MB groß sein.';
            return;
        }

        const extension = file?.name.slice(file.name.lastIndexOf('.')).toLowerCase() ?? '';
        if (file && !allowedUploadExtensions.has(extension)) {
            input.value = '';
            this.selectedFile = null;
            this.error = 'Erlaubt sind nur PDF-, Word-, Excel-, PowerPoint- und TXT-Dateien.';
            return;
        }

        this.selectedFile = file;
    }

    folderPath(folder: FolderItem): string {
        const names = [folder.name];
        let parentId = folder.containingFolder;
        let remaining = this.folders.length;

        while (parentId !== null && remaining-- > 0) {
            const parent = this.folders.find((item) => item.id === parentId);
            if (!parent) break;
            names.unshift(parent.name);
            parentId = parent.containingFolder;
        }

        return names.join(' / ');
    }

    cancelDocumentForm(): void {
        this.documentDialog.nativeElement.close();
        this.editingDocument = null;
        this.documentName = '';
        this.documentDescription = '';
        this.selectedFile = null;
        this.uploadFolderId = null;
        if (this.documentFileInput) this.documentFileInput.nativeElement.value = '';
    }

    async saveDocument(): Promise<void> {
        if (this.documentBusy || !this.documentName.trim() || !this.documentDescription.trim()
            || (!this.editingDocument && !this.selectedFile)) return;
        this.documentBusy = true;
        this.error = '';
        const isNew = this.editingDocument === null;
        try {
            const options = {headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})};
            let saved: DocumentItem;
            if (isNew && this.selectedFile) {
                const formData = new FormData();
                formData.append('Name', this.documentName.trim());
                formData.append('Description', this.documentDescription.trim());
                formData.append('File', this.selectedFile, this.selectedFile.name);
                if (this.uploadFolderId !== null) {
                    formData.append('ContainingFolder', this.uploadFolderId.toString());
                }
                saved = await firstValueFrom(this.http.post<DocumentItem>(
                    `${this.apiUrl}/documents/upload`, formData, options));
            } else if (this.editingDocument) {
                const document = {
                    ...this.editingDocument,
                    name: this.documentName.trim(),
                    description: this.documentDescription.trim()
                };
                saved = await firstValueFrom(this.http.put<DocumentItem>(
                    `${this.apiUrl}/documents/${document.id}`, document, options));
            } else {
                return;
            }

            this.documents = isNew
                ? [...this.documents, saved]
                : this.documents.map((item) => item.id === saved.id ? saved : item);
            if (isNew) {
                this.currentFolderId = saved.containingFolder;
                void this.searchDocuments('');
            } else if (this.searchTerm.trim()) {
                void this.searchDocuments(this.searchTerm);
            }
            this.cancelDocumentForm();
        } catch (error) {
            const status = error instanceof HttpErrorResponse ? error.status : 0;
            this.error = status === 0
                ? 'Backend nicht erreichbar.'
                : status === 401
                    ? 'Sitzung abgelaufen. Bitte erneut anmelden.'
                    : status === 404
                        ? 'Der ausgewählte Ordner wurde nicht gefunden.'
                        : status === 413
                            ? 'Die Datei darf höchstens 15 MB groß sein.'
                        : status === 400 && error instanceof HttpErrorResponse && typeof error.error === 'string'
                            ? error.error
                            : 'Dokument konnte nicht gespeichert werden.';
        } finally {
            this.documentBusy = false;
        }
    }

    // Löscht ein Dokument auf dem Server und lädt die sichtbaren Daten neu.
    async deleteDocument(document: DocumentItem): Promise<void> {
        if (this.documentBusy || !window.confirm(`Dokument "${document.name}" löschen?`)) return;
        this.documentBusy = true;
        this.error = '';
        try {
            await firstValueFrom(this.http.delete(`${this.apiUrl}/documents/${document.id}`, {
                headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})
            }));
            this.documents = this.documents.filter((item) => item.id !== document.id);
            this.searchResults = this.searchResults?.filter((item) => item.id !== document.id) ?? null;
        } catch {
            this.error = 'Dokument konnte nicht gelöscht werden.';
        } finally {
            this.documentBusy = false;
        }
    }

    showLogin(): void {
        this.screen = 'login';
        this.error = '';
    }

    showRegister(): void {
        this.screen = 'register';
        this.error = '';
    }

    validationMessage(field: NgModel, label: string): string {
        const errors = field.errors;
        if (errors?.['required']) return `${label} ist erforderlich.`;
        if (errors?.['email']) return 'Bitte eine gültige E-Mail-Adresse eingeben.';
        if (errors?.['minlength']) return `${label} muss mindestens ${errors['minlength'].requiredLength} Zeichen enthalten.`;
        if (errors?.['maxlength']) return `${label} darf höchstens ${errors['maxlength'].requiredLength} Zeichen enthalten.`;
        if (errors?.['pattern']) return `${label} darf nicht nur aus Leerzeichen bestehen.`;
        return '';
    }

    // Prüft das Login-Formular, ruft den Login-Endpunkt auf und übernimmt das Token.
    async login(form: NgForm): Promise<void> {
        if (this.authBusy) return;      //wenn ein login oder register schon läuft, dann abbrechen
        if (form.invalid) {             //wenn das Formular nicht valide ist, dann alle Felder als touched markieren
            form.control.markAllAsTouched();
            return;
        }
        this.authBusy = true;
        this.error = '';
        try {
            const response = await firstValueFrom(this.http.post<TokenResponse>(`${this.apiUrl}/auth/login`, {
                username: this.username, password: this.password
            }));
            await this.openDocuments(response.token);
        } catch (error) {
            this.error = error instanceof HttpErrorResponse && error.status === 0
                ? 'Backend nicht erreichbar.'
                : 'Benutzername oder Passwort ist falsch.';
        } finally {
            this.authBusy = false;
        }
    }

    // Sendet die Registrierungsdaten; nach Erfolg wird die Person direkt angemeldet.
    async register(form: NgForm): Promise<void> {
        if (this.authBusy) return;
        if (form.invalid) {
            form.control.markAllAsTouched();
            return;
        }
        this.authBusy = true;
        this.error = '';
        try {
            const response = await firstValueFrom(this.http.post<TokenResponse>(`${this.apiUrl}/auth/register`, {
                username: this.username,
                password: this.password,
                email: this.email,
                firstName: this.firstName,
                lastName: this.lastName
            }));
            await this.openDocuments(response.token);
        } catch (error) {
            this.error = error instanceof HttpErrorResponse && error.status === 0
                ? 'Backend nicht erreichbar.'
                : error instanceof HttpErrorResponse && error.status === 409
                    ? 'Benutzername oder E-Mail-Adresse existiert bereits.'
                    : 'Registrierung fehlgeschlagen.';
        } finally {
            this.authBusy = false;
        }
    }

    // Entfernt lokale Sitzungsdaten und kehrt zum Login zurück.
    logout(): void {
        this.token = '';
        this.documents = [];
        this.searchResults = null;
        this.searchRequestId++;
        this.searchBusy = false;
        this.searchError = '';
        this.selectedDocument = null;
        this.folders = [];
        this.currentFolderId = null;
        this.searchTerm = '';
        this.cancelFolderForm();
        this.cancelDocumentForm();
        this.profile = null;
        this.username = '';
        this.password = '';
        this.showLogin();
    }

    // Lädt das eigene Profil mit dem JWT aus dem Authorization-Header.
    async showProfile(): Promise<void> {
        if (!this.token) return;
        try {
            this.profile = await firstValueFrom(this.http.get<UserProfile>(`${this.apiUrl}/auth/me`, {
                headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})
            }));
            this.screen = 'profile';
        } catch {
            this.error = 'Profil konnte nicht geladen werden.';
        }
    }

    showDocuments(): void {
        this.screen = 'documents';
        this.selectedDocument = null;
        this.error = '';
    }

    // Macht aus der Dateiendung ein kurzes, lesbares Label.
    fileType(fileName: string): string {
        const extension = fileName.split('.').pop()?.toLowerCase();
        if (extension === 'pdf') return 'PDF';
        if (extension === 'doc' || extension === 'docx') return 'DOCX';
        if (extension === 'xls' || extension === 'xlsx') return 'XLSX';
        if (extension === 'ppt' || extension === 'pptx') return 'PPTX';
        if (extension === 'txt') return 'TXT';
        return extension?.toUpperCase() || 'DATEI';
    }

    // Formatiert eine Dateigröße aus Bytes in eine passende Einheit.
    formatFileSize(sizeBytes: number | null | undefined): string {
        if (sizeBytes == null || !Number.isFinite(sizeBytes) || sizeBytes < 0) return '';
        if (sizeBytes < 1024) return `${sizeBytes} Bytes`;
        const units = ['KB', 'MB', 'GB', 'TB'];
        let size = sizeBytes / 1024;
        let unit = 0;
        while (size >= 1024 && unit < units.length - 1) {
            size /= 1024;
            unit++;
        }
        return `${new Intl.NumberFormat('de-DE', {maximumFractionDigits: 1}).format(size)} ${units[unit]}`;
    }

    // Speichert das erhaltene Token und lädt die Daten für die Hauptansicht.
    private async openDocuments(token: string): Promise<void> {
        this.token = token;
        try {
            await this.loadContent();
            this.error = '';
            this.screen = 'documents';
        } catch {
            this.token = '';
            this.error = 'Dateien und Ordner konnten nicht geladen werden.';
        }
    }

    // Lädt Dokumente und Ordner parallel und legt beide Listen im Komponentenstatus ab.
    private async loadContent(): Promise<void> {
        const options = {headers: new HttpHeaders({Authorization: `Bearer ${this.token}`})};
        const [documents, folders] = await Promise.all([
            firstValueFrom(this.http.get<DocumentItem[]>(`${this.apiUrl}/documents`, options)),
            firstValueFrom(this.http.get<FolderItem[]>(`${this.apiUrl}/folders`, options))
        ]);
        this.documents = documents;
        this.folders = folders;
    }
}
