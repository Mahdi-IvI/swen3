package at.swen3.dms

import android.net.Uri
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FloatingActionButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedOutputStream
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.util.UUID

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent { MaterialTheme { DmsApp() } }
    }
}

private data class DmsDocument(
    val id: Int,
    val name: String,
    val description: String,
    val fileName: String,
    val sizeBytes: Long?,
    val summary: String?,
    val containingFolder: Int?
) {
    companion object {
        fun from(json: JSONObject) = DmsDocument(
            id = json.optInt("id"),
            name = json.optString("name"),
            description = json.optString("description"),
            fileName = json.optString("fileName"),
            sizeBytes = if (json.isNull("sizeBytes")) null else json.optLong("sizeBytes"),
            summary = if (json.isNull("summary")) null else json.optString("summary").takeIf(String::isNotBlank),
            containingFolder = if (json.isNull("containingFolder")) null else json.optInt("containingFolder")
        )
    }
}

private data class DmsFolder(
    val id: Int,
    val name: String,
    val description: String,
    val containingFolder: Int?
) {
    companion object {
        fun from(json: JSONObject) = DmsFolder(
            id = json.optInt("id"),
            name = json.optString("name"),
            description = json.optString("description"),
            containingFolder = if (json.isNull("containingFolder")) null else json.optInt("containingFolder")
        )
    }
}

private data class UserProfile(val firstName: String, val lastName: String)

private class ApiFailure(val status: Int, message: String) : Exception(message)

private class DmsApi(baseUrl: String) {
    private val root = baseUrl.trim().trimEnd('/')

    private suspend fun request(
        method: String,
        path: String,
        token: String? = null,
        body: ByteArray? = null,
        contentType: String? = null
    ): String = withContext(Dispatchers.IO) {
        val connection = (URL(root + path).openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = 12_000
            readTimeout = 30_000
            if (token != null) setRequestProperty("Authorization", "Bearer $token")
            if (body != null) {
                doOutput = true
                setRequestProperty("Content-Type", contentType ?: "application/json; charset=utf-8")
            }
        }
        try {
            if (body != null) connection.outputStream.use { it.write(body) }
            val status = connection.responseCode
            val stream = if (status in 200..299) connection.inputStream else connection.errorStream
            val response = stream?.bufferedReader()?.use { it.readText() }.orEmpty()
            if (status !in 200..299) {
                throw ApiFailure(status, response.ifBlank { "HTTP $status" })
            }
            response
        } finally {
            connection.disconnect()
        }
    }

    suspend fun login(username: String, password: String): String =
        JSONObject(request("POST", "/api/auth/login", body = JSONObject()
            .put("username", username).put("password", password).toString().toByteArray())).getString("token")

    suspend fun register(username: String, password: String, email: String, firstName: String, lastName: String): String =
        JSONObject(request("POST", "/api/auth/register", body = JSONObject()
            .put("username", username).put("password", password).put("email", email)
            .put("firstName", firstName).put("lastName", lastName).toString().toByteArray())).getString("token")

    suspend fun profile(token: String): UserProfile {
        val json = JSONObject(request("GET", "/api/auth/me", token))
        return UserProfile(json.optString("firstName"), json.optString("lastName"))
    }

    suspend fun documents(token: String): List<DmsDocument> =
        JSONArray(request("GET", "/api/documents", token)).objects().map(DmsDocument::from)

    suspend fun search(token: String, term: String): List<DmsDocument> {
        val encoded = URLEncoder.encode(term, Charsets.UTF_8.name())
        return JSONArray(request("GET", "/api/documents/search?term=$encoded", token)).objects().map(DmsDocument::from)
    }

    suspend fun document(token: String, id: Int): DmsDocument =
        DmsDocument.from(JSONObject(request("GET", "/api/documents/$id", token)))

    suspend fun folders(token: String): List<DmsFolder> =
        JSONArray(request("GET", "/api/folders", token)).objects().map(DmsFolder::from)

    suspend fun saveFolder(token: String, id: Int?, name: String, description: String, parentId: Int?): DmsFolder {
        val body = JSONObject().put("name", name).put("description", description)
            .put("containingFolder", parentId ?: JSONObject.NULL)
        val path = if (id == null) "/api/folders" else "/api/folders/$id"
        val method = if (id == null) "POST" else "PUT"
        return DmsFolder.from(JSONObject(request(method, path, token, body.toString().toByteArray())))
    }

    suspend fun deleteFolder(token: String, id: Int) {
        request("DELETE", "/api/folders/$id", token)
    }

    suspend fun saveDocument(token: String, document: DmsDocument, name: String, description: String): DmsDocument {
        val body = JSONObject().put("id", document.id).put("name", name).put("description", description)
            .put("fileName", document.fileName)
            .put("sizeBytes", document.sizeBytes ?: JSONObject.NULL)
            .put("containingFolder", document.containingFolder ?: JSONObject.NULL)
        return DmsDocument.from(JSONObject(request("PUT", "/api/documents/${document.id}", token,
            body.toString().toByteArray())))
    }

    suspend fun deleteDocument(token: String, id: Int) {
        request("DELETE", "/api/documents/$id", token)
    }

    suspend fun upload(
        context: android.content.Context,
        token: String,
        name: String,
        description: String,
        folderId: Int?,
        uri: Uri
    ): DmsDocument = withContext(Dispatchers.IO) {
        val resolver = context.contentResolver
        val fileName = resolver.query(uri, arrayOf(android.provider.OpenableColumns.DISPLAY_NAME), null, null, null)
            ?.use { cursor -> if (cursor.moveToFirst()) cursor.getString(0) else null }
            ?: "upload.bin"
        val fileBytes = resolver.openInputStream(uri)?.use { input ->
            val output = java.io.ByteArrayOutputStream()
            val buffer = ByteArray(8 * 1024)
            var total = 0
            while (true) {
                val count = input.read(buffer)
                if (count < 0) break
                total += count
                if (total > 15 * 1024 * 1024) throw ApiFailure(413, "Die Datei darf höchstens 15 MB groß sein.")
                output.write(buffer, 0, count)
            }
            output.toByteArray()
        } ?: throw IllegalStateException("Datei konnte nicht gelesen werden.")
        val boundary = "Dms-${UUID.randomUUID()}"
        val connection = (URL(root + "/api/documents/upload").openConnection() as HttpURLConnection).apply {
            requestMethod = "POST"
            connectTimeout = 12_000
            readTimeout = 60_000
            doOutput = true
            setRequestProperty("Authorization", "Bearer $token")
            setRequestProperty("Content-Type", "multipart/form-data; boundary=$boundary")
        }
        try {
            BufferedOutputStream(connection.outputStream).use { out ->
                fun field(fieldName: String, value: String) {
                    out.write("--$boundary\r\nContent-Disposition: form-data; name=\"$fieldName\"\r\n\r\n$value\r\n".toByteArray())
                }
                field("Name", name)
                field("Description", description)
                if (folderId != null) field("ContainingFolder", folderId.toString())
                val safeName = fileName.replace("\\", "_").replace("/", "_").replace("\"", "_")
                    .replace("\r", "_").replace("\n", "_")
                out.write("--$boundary\r\nContent-Disposition: form-data; name=\"File\"; filename=\"$safeName\"\r\nContent-Type: ${resolver.getType(uri) ?: "application/octet-stream"}\r\n\r\n".toByteArray())
                out.write(fileBytes)
                out.write("\r\n--$boundary--\r\n".toByteArray())
            }
            val status = connection.responseCode
            val stream = if (status in 200..299) connection.inputStream else connection.errorStream
            val response = stream?.bufferedReader()?.use { it.readText() }.orEmpty()
            if (status !in 200..299) throw ApiFailure(status, response.ifBlank { "HTTP $status" })
            DmsDocument.from(JSONObject(response))
        } finally {
            connection.disconnect()
        }
    }

    private fun JSONArray.objects(): List<JSONObject> = (0 until length()).map { getJSONObject(it) }
}

private enum class MainTab { FILES, PROFILE }

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun DmsApp() {
    val context = LocalContext.current
    val preferences = remember { context.getSharedPreferences("dms", 0) }
    var baseUrl by rememberSaveable { mutableStateOf(preferences.getString("api_url", BuildConfig.DEFAULT_API_URL) ?: BuildConfig.DEFAULT_API_URL) }
    var api by remember { mutableStateOf(DmsApi(baseUrl)) }
    var token by remember { mutableStateOf<String?>(null) }
    var isRegister by rememberSaveable { mutableStateOf(false) }
    var username by rememberSaveable { mutableStateOf("") }
    var password by rememberSaveable { mutableStateOf("") }
    var firstName by rememberSaveable { mutableStateOf("") }
    var lastName by rememberSaveable { mutableStateOf("") }
    var email by rememberSaveable { mutableStateOf("") }
    var profile by remember { mutableStateOf<UserProfile?>(null) }
    var documents by remember { mutableStateOf(emptyList<DmsDocument>()) }
    var folders by remember { mutableStateOf(emptyList<DmsFolder>()) }
    var searchResults by remember { mutableStateOf<List<DmsDocument>?>(null) }
    var searchTerm by rememberSaveable { mutableStateOf("") }
    var currentFolderId by remember { mutableStateOf<Int?>(null) }
    var selectedDocument by remember { mutableStateOf<DmsDocument?>(null) }
    var selectedTab by remember { mutableStateOf(MainTab.FILES) }
    var error by remember { mutableStateOf("") }
    var busy by remember { mutableStateOf(false) }
    var folderEditor by remember { mutableStateOf<DmsFolder?>(null) }
    var showFolderEditor by remember { mutableStateOf(false) }
    var documentEditor by remember { mutableStateOf<DmsDocument?>(null) }
    var showDocumentEditor by remember { mutableStateOf(false) }
    var pendingUploadUri by remember { mutableStateOf<Uri?>(null) }
    var pendingUploadFileName by remember { mutableStateOf<String?>(null) }
    var searchJob by remember { mutableStateOf<Job?>(null) }
    var confirmation by remember { mutableStateOf<Pair<String, () -> Unit>?>(null) }
    val scope = rememberCoroutineScope()
    val filePicker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) {
            val pickedName = runCatching {
                context.contentResolver.query(uri, arrayOf(android.provider.OpenableColumns.DISPLAY_NAME), null, null, null)
                    ?.use { cursor -> if (cursor.moveToFirst()) cursor.getString(0) else null }
            }.getOrNull()
            val extension = pickedName?.substringAfterLast('.', "")?.lowercase()
            if (extension == null || extension !in setOf("pdf", "docx", "xlsx", "pptx", "txt")) {
                pendingUploadUri = null
                pendingUploadFileName = null
                error = "Erlaubt sind PDF-, DOCX-, XLSX-, PPTX- und TXT-Dateien."
            } else {
                pendingUploadUri = uri
                pendingUploadFileName = pickedName
                error = ""
            }
        }
    }

    fun refreshContent(activeToken: String, onDone: (() -> Unit)? = null) {
        scope.launch {
            busy = true
            error = ""
            try {
                val (newDocuments, newFolders) = withContext(Dispatchers.IO) {
                    api.documents(activeToken) to api.folders(activeToken)
                }
                documents = newDocuments
                folders = newFolders
                onDone?.invoke()
            } catch (failure: Exception) {
                error = failure.message ?: "Dateien und Ordner konnten nicht geladen werden."
            } finally {
                busy = false
            }
        }
    }

    LaunchedEffect(baseUrl) {
        api = DmsApi(baseUrl)
    }

    if (token == null) {
        AuthScreen(
            isRegister = isRegister,
            username = username,
            password = password,
            firstName = firstName,
            lastName = lastName,
            email = email,
            baseUrl = baseUrl,
            error = error,
            busy = busy,
            onUsername = { username = it },
            onPassword = { password = it },
            onFirstName = { firstName = it },
            onLastName = { lastName = it },
            onEmail = { email = it },
            onBaseUrl = { baseUrl = it.trim(); preferences.edit().putString("api_url", baseUrl).apply() },
            onToggle = { isRegister = !isRegister; error = "" },
            onSubmit = {
                if (username.trim().length < 3 || password.length < 8 ||
                    (isRegister && (firstName.isBlank() || lastName.isBlank() || email.isBlank()))) {
                    error = "Bitte fülle alle Pflichtfelder aus und prüfe die Mindestlänge."
                } else {
                    scope.launch {
                        busy = true
                        error = ""
                        try {
                            val newToken = withContext(Dispatchers.IO) {
                                if (isRegister) api.register(username.trim(), password, email.trim(), firstName.trim(), lastName.trim())
                                else api.login(username.trim(), password)
                            }
                            token = newToken
                            password = ""
                            selectedTab = MainTab.FILES
                            refreshContent(newToken)
                            scope.launch { profile = runCatching { withContext(Dispatchers.IO) { api.profile(newToken) } }.getOrNull() }
                        } catch (failure: Exception) {
                            error = authError(failure)
                        } finally {
                            busy = false
                        }
                    }
                }
            }
        )
        return
    }

    val activeToken = token ?: return
    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text(selectedDocument?.name ?: if (selectedTab == MainTab.PROFILE) "Mein Profil" else "Dateien") },
                navigationIcon = {
                    if (selectedDocument != null) TextButton(onClick = { selectedDocument = null }) { Text("‹") }
                },
                actions = {
                    if (selectedDocument == null) TextButton(onClick = {
                        token = null; documents = emptyList(); folders = emptyList(); profile = null
                        selectedDocument = null; searchResults = null; currentFolderId = null
                    }) { Text("Abmelden") }
                }
            )
        },
        bottomBar = {
            if (selectedDocument == null) {
                NavigationBar {
                    NavigationBarItem(selectedTab == MainTab.FILES, onClick = { selectedTab = MainTab.FILES },
                        icon = { Text("▤") }, label = { Text("Dateien") })
                    NavigationBarItem(selectedTab == MainTab.PROFILE, onClick = {
                        selectedTab = MainTab.PROFILE
                        scope.launch {
                            try {
                                profile = withContext(Dispatchers.IO) { api.profile(activeToken) }
                                error = ""
                            } catch (_: Exception) {
                                profile = null
                                error = "Profil konnte nicht geladen werden."
                            }
                        }
                    }, icon = { Text("●") }, label = { Text("Profil") })
                }
            }
        },
        floatingActionButton = {
            if (selectedTab == MainTab.FILES && selectedDocument == null) {
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    FloatingActionButton(onClick = { folderEditor = null; showFolderEditor = true }) { Text("+ Ordner") }
                    FloatingActionButton(onClick = {
                        documentEditor = null
                        pendingUploadUri = null
                        pendingUploadFileName = null
                        showDocumentEditor = true
                    }) { Text("+ Datei") }
                }
            }
        }
    ) { padding ->
        when {
            selectedDocument != null -> DocumentDetail(
                document = selectedDocument!!,
                folderName = folderName(folders, selectedDocument!!.containingFolder),
                busy = busy,
                error = error,
                onEdit = { documentEditor = selectedDocument; showDocumentEditor = true },
                onDelete = {
                    val document = selectedDocument!!
                    confirmation = "Dokument \"${document.name}\" löschen?" to {
                        scope.launch {
                            busy = true
                            try {
                                withContext(Dispatchers.IO) { api.deleteDocument(activeToken, document.id) }
                                documents = documents.filterNot { it.id == document.id }
                                searchResults = searchResults?.filterNot { it.id == document.id }
                                selectedDocument = null
                            } catch (failure: Exception) { error = failure.message ?: "Dokument konnte nicht gelöscht werden." }
                            finally { busy = false }
                        }
                    }
                },
                modifier = Modifier.padding(padding)
            )
            selectedTab == MainTab.PROFILE -> ProfileScreen(profile, error, Modifier.padding(padding))
            else -> FilesScreen(
                documents = searchResults ?: documents,
                folders = folders,
                currentFolderId = currentFolderId,
                searchTerm = searchTerm,
                busy = busy,
                error = error,
                onSearchChange = { value ->
                    searchTerm = value
                    searchJob?.cancel()
                    if (value.isBlank()) searchResults = null else searchJob = scope.launch {
                        delay(300)
                        try { searchResults = withContext(Dispatchers.IO) { api.search(activeToken, value.trim()) }; error = "" }
                        catch (failure: Exception) { error = failure.message ?: "Suche fehlgeschlagen." }
                    }
                },
                onOpenFolder = { currentFolderId = it },
                onOpenDocument = { document ->
                    scope.launch {
                        busy = true
                        error = ""
                        try { selectedDocument = withContext(Dispatchers.IO) { api.document(activeToken, document.id) } }
                        catch (failure: Exception) { error = failure.message ?: "Details konnten nicht geladen werden." }
                        finally { busy = false }
                    }
                },
                onEditFolder = { folderEditor = it; showFolderEditor = true },
                onDeleteFolder = { folder ->
                    confirmation = "Ordner \"${folder.name}\" mit Unterordnern und Dokumenten löschen?" to {
                        scope.launch {
                            busy = true
                            try {
                                withContext(Dispatchers.IO) { api.deleteFolder(activeToken, folder.id) }
                                refreshContent(activeToken)
                            } catch (failure: Exception) { error = failure.message ?: "Ordner konnte nicht gelöscht werden." }
                            finally { busy = false }
                        }
                    }
                },
                onEditDocument = { documentEditor = it; showDocumentEditor = true },
                onDeleteDocument = { document ->
                    confirmation = "Dokument \"${document.name}\" löschen?" to {
                        scope.launch {
                            busy = true
                            try {
                                withContext(Dispatchers.IO) { api.deleteDocument(activeToken, document.id) }
                                documents = documents.filterNot { it.id == document.id }
                                searchResults = searchResults?.filterNot { it.id == document.id }
                            } catch (failure: Exception) { error = failure.message ?: "Dokument konnte nicht gelöscht werden." }
                            finally { busy = false }
                        }
                    }
                },
                modifier = Modifier.padding(padding)
            )
        }
    }

    if (showFolderEditor) {
        FolderEditorDialog(folderEditor, currentFolderId, onDismiss = { showFolderEditor = false }, onSave = { name, description ->
            scope.launch {
                busy = true
                try {
                    val saved = withContext(Dispatchers.IO) { api.saveFolder(activeToken, folderEditor?.id, name, description, currentFolderId) }
                    folders = if (folderEditor == null) folders + saved else folders.map { if (it.id == saved.id) saved else it }
                    showFolderEditor = false
                    error = ""
                } catch (failure: Exception) { error = failure.message ?: "Ordner konnte nicht gespeichert werden." }
                finally { busy = false }
            }
        })
    }

    if (showDocumentEditor) {
        DocumentEditorDialog(
            existing = documentEditor,
            folders = folders,
            initialFolderId = currentFolderId,
            fileName = pendingUploadFileName,
            onPickFile = { filePicker.launch(arrayOf("application/pdf", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.openxmlformats-officedocument.presentationml.presentation", "text/plain")) },
            onDismiss = { showDocumentEditor = false },
            onSave = { name, description, folderId ->
                scope.launch {
                    busy = true
                    try {
                        val saved = if (documentEditor == null) {
                            val uri = pendingUploadUri ?: throw IllegalStateException("Bitte wähle eine Datei aus.")
                            withContext(Dispatchers.IO) { api.upload(context, activeToken, name, description, folderId, uri) }
                        } else {
                            withContext(Dispatchers.IO) { api.saveDocument(activeToken, documentEditor!!, name, description) }
                        }
                        documents = if (documentEditor == null) documents + saved else documents.map { if (it.id == saved.id) saved else it }
                        if (documentEditor != null && selectedDocument?.id == saved.id) selectedDocument = saved
                        if (documentEditor == null) currentFolderId = saved.containingFolder
                        showDocumentEditor = false
                        pendingUploadUri = null
                        pendingUploadFileName = null
                        error = ""
                    } catch (failure: Exception) { error = apiError(failure) }
                    finally { busy = false }
                }
            }
        )
    }

    confirmation?.let { (message, action) ->
        AlertDialog(
            onDismissRequest = { confirmation = null },
            title = { Text("Löschen bestätigen") },
            text = { Text(message) },
            confirmButton = { TextButton(onClick = { confirmation = null; action() }) { Text("Löschen") } },
            dismissButton = { TextButton(onClick = { confirmation = null }) { Text("Abbrechen") } }
        )
    }
}

@Composable
private fun AuthScreen(
    isRegister: Boolean,
    username: String,
    password: String,
    firstName: String,
    lastName: String,
    email: String,
    baseUrl: String,
    error: String,
    busy: Boolean,
    onUsername: (String) -> Unit,
    onPassword: (String) -> Unit,
    onFirstName: (String) -> Unit,
    onLastName: (String) -> Unit,
    onEmail: (String) -> Unit,
    onBaseUrl: (String) -> Unit,
    onToggle: () -> Unit,
    onSubmit: () -> Unit
) {
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp, vertical = 32.dp),
        verticalArrangement = Arrangement.Center) {
        Text("Dokumentenverwaltung", style = MaterialTheme.typography.headlineMedium, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(8.dp))
        Text(if (isRegister) "Konto erstellen" else "Bei deinem Konto anmelden", style = MaterialTheme.typography.titleMedium)
        Spacer(Modifier.height(20.dp))
        if (isRegister) {
            OutlinedTextField(firstName, onFirstName, label = { Text("Vorname") }, modifier = Modifier.fillMaxWidth(), singleLine = true)
            OutlinedTextField(lastName, onLastName, label = { Text("Nachname") }, modifier = Modifier.fillMaxWidth(), singleLine = true)
            OutlinedTextField(email, onEmail, label = { Text("E-Mail-Adresse") }, modifier = Modifier.fillMaxWidth(), singleLine = true)
        }
        OutlinedTextField(username, onUsername, label = { Text("Benutzername") }, modifier = Modifier.fillMaxWidth(), singleLine = true)
        OutlinedTextField(password, onPassword, label = { Text("Passwort") }, modifier = Modifier.fillMaxWidth(), singleLine = true, visualTransformation = PasswordVisualTransformation())
        Spacer(Modifier.height(12.dp))
        OutlinedTextField(baseUrl, onBaseUrl, label = { Text("API-Adresse") }, modifier = Modifier.fillMaxWidth(), singleLine = true)
        if (error.isNotBlank()) Text(error, color = MaterialTheme.colorScheme.error, modifier = Modifier.padding(top = 10.dp))
        Spacer(Modifier.height(14.dp))
        Button(onClick = onSubmit, enabled = !busy, modifier = Modifier.fillMaxWidth()) {
            if (busy) CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp) else Text(if (isRegister) "Konto erstellen" else "Anmelden")
        }
        TextButton(onClick = onToggle, modifier = Modifier.align(Alignment.CenterHorizontally)) {
            Text(if (isRegister) "Ich habe bereits ein Konto" else "Neues Konto erstellen")
        }
    }
}

@Composable
private fun FilesScreen(
    documents: List<DmsDocument>,
    folders: List<DmsFolder>,
    currentFolderId: Int?,
    searchTerm: String,
    busy: Boolean,
    error: String,
    onSearchChange: (String) -> Unit,
    onOpenFolder: (Int?) -> Unit,
    onOpenDocument: (DmsDocument) -> Unit,
    onEditFolder: (DmsFolder) -> Unit,
    onDeleteFolder: (DmsFolder) -> Unit,
    onEditDocument: (DmsDocument) -> Unit,
    onDeleteDocument: (DmsDocument) -> Unit,
    modifier: Modifier = Modifier
) {
    val visibleFolders = folders.filter { it.containingFolder == currentFolderId }
    val visibleDocuments = documents.filter { it.containingFolder == currentFolderId }
    val parentId = folders.firstOrNull { it.id == currentFolderId }?.containingFolder
    Column(modifier.fillMaxSize().padding(horizontal = 16.dp)) {
        OutlinedTextField(searchTerm, onSearchChange, label = { Text("Dateien durchsuchen") }, modifier = Modifier.fillMaxWidth().padding(top = 6.dp), singleLine = true)
        if (currentFolderId != null) {
            TextButton(onClick = { onOpenFolder(parentId) }) { Text("‹ Zurück · ${folderName(folders, currentFolderId)}") }
        } else {
            Text("Hauptordner", style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(vertical = 10.dp))
        }
        if (busy) LinearProgress()
        if (error.isNotBlank()) Text(error, color = MaterialTheme.colorScheme.error, modifier = Modifier.padding(vertical = 8.dp))
        val noResults = visibleFolders.isEmpty() && visibleDocuments.isEmpty()
        if (noResults && !busy) Text(if (searchTerm.isBlank()) "Keine Dateien oder Ordner vorhanden." else "Keine Treffer.", modifier = Modifier.padding(top = 24.dp))
        LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.weight(1f).padding(bottom = 96.dp)) {
            items(visibleFolders, key = { "folder-${it.id}" }) { folder ->
                FolderCard(folder, onOpen = { onOpenFolder(folder.id) }, onEdit = { onEditFolder(folder) }, onDelete = { onDeleteFolder(folder) })
            }
            items(visibleDocuments, key = { "document-${it.id}" }) { document ->
                DocumentCard(document, onOpen = { onOpenDocument(document) }, onEdit = { onEditDocument(document) }, onDelete = { onDeleteDocument(document) })
            }
        }
    }
}

@Composable
private fun FolderCard(folder: DmsFolder, onOpen: () -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
    Card(Modifier.fillMaxWidth()) {
        Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f).clickable(onClick = onOpen)) {
                Text("📁  ${folder.name}", fontWeight = FontWeight.SemiBold)
                if (folder.description.isNotBlank()) Text(folder.description, style = MaterialTheme.typography.bodySmall)
            }
            OverflowActions(onEdit, onDelete)
        }
    }
}

@Composable
private fun DocumentCard(document: DmsDocument, onOpen: () -> Unit, onEdit: () -> Unit, onDelete: () -> Unit) {
    Card(Modifier.fillMaxWidth()) {
        Row(Modifier.padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f).clickable(onClick = onOpen)) {
                Text(document.name, fontWeight = FontWeight.SemiBold)
                Text(document.fileName, style = MaterialTheme.typography.bodySmall)
                val size = document.sizeBytes?.let(::formatSize)
                Text(listOfNotNull(document.fileName.substringAfterLast('.', "Datei").uppercase(), size).joinToString(" · "),
                    style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                if (document.description.isNotBlank()) Text(document.description, style = MaterialTheme.typography.bodySmall, maxLines = 2)
            }
            OverflowActions(onEdit, onDelete)
        }
    }
}

@Composable
private fun OverflowActions(onEdit: () -> Unit, onDelete: () -> Unit) {
    var expanded by remember { mutableStateOf(false) }
    Box {
        TextButton(onClick = { expanded = true }) { Text("⋮") }
        DropdownMenu(expanded = expanded, onDismissRequest = { expanded = false }) {
            DropdownMenuItem(text = { Text("Bearbeiten") }, onClick = { expanded = false; onEdit() })
            DropdownMenuItem(text = { Text("Löschen") }, onClick = { expanded = false; onDelete() })
        }
    }
}

@Composable
private fun DocumentDetail(
    document: DmsDocument,
    folderName: String,
    busy: Boolean,
    error: String,
    onEdit: () -> Unit,
    onDelete: () -> Unit,
    modifier: Modifier = Modifier
) {
    Column(modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(20.dp)) {
        Text(document.fileName, style = MaterialTheme.typography.titleMedium, color = MaterialTheme.colorScheme.primary)
        Spacer(Modifier.height(12.dp))
        Text("Beschreibung", style = MaterialTheme.typography.labelLarge)
        Text(document.description.ifBlank { "Keine Beschreibung" })
        Spacer(Modifier.height(12.dp))
        Text("Ordner", style = MaterialTheme.typography.labelLarge)
        Text(folderName)
        document.sizeBytes?.let { Text("Dateigröße: ${formatSize(it)}", modifier = Modifier.padding(top = 8.dp)) }
        Spacer(Modifier.height(20.dp))
        Text("Zusammenfassung", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
        Spacer(Modifier.height(6.dp))
        Text(document.summary ?: "Noch keine Zusammenfassung verfügbar.")
        if (busy) LinearProgress()
        if (error.isNotBlank()) Text(error, color = MaterialTheme.colorScheme.error, modifier = Modifier.padding(top = 8.dp))
        Spacer(Modifier.height(22.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            OutlinedButton(onClick = onEdit) { Text("Bearbeiten") }
            OutlinedButton(onClick = onDelete) { Text("Dokument löschen") }
        }
    }
}

@Composable
private fun ProfileScreen(profile: UserProfile?, error: String, modifier: Modifier = Modifier) {
    Column(modifier.fillMaxSize().padding(24.dp)) {
        Text("Mein Profil", style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(18.dp))
        if (profile == null) {
            Text(error.ifBlank { "Profil wird geladen…" })
        } else {
            Text("Vorname", style = MaterialTheme.typography.labelLarge)
            Text(profile.firstName)
            Spacer(Modifier.height(12.dp))
            Text("Nachname", style = MaterialTheme.typography.labelLarge)
            Text(profile.lastName)
        }
    }
}

@Composable
private fun FolderEditorDialog(existing: DmsFolder?, parentId: Int?, onDismiss: () -> Unit, onSave: (String, String) -> Unit) {
    var name by remember(existing) { mutableStateOf(existing?.name.orEmpty()) }
    var description by remember(existing) { mutableStateOf(existing?.description.orEmpty()) }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(if (existing == null) "Ordner erstellen" else "Ordner bearbeiten") },
        text = {
            Column {
                OutlinedTextField(name, { name = it }, label = { Text("Name") }, singleLine = true)
                OutlinedTextField(description, { description = it }, label = { Text("Beschreibung") }, singleLine = true)
                Text("Speicherort: ${if (parentId == null) "Hauptordner" else "Unterordner"}", style = MaterialTheme.typography.bodySmall)
            }
        },
        confirmButton = { TextButton(onClick = { onSave(name.trim(), description.trim()) }, enabled = name.isNotBlank() && description.isNotBlank()) { Text("Speichern") } },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } }
    )
}

@Composable
private fun DocumentEditorDialog(
    existing: DmsDocument?,
    folders: List<DmsFolder>,
    initialFolderId: Int?,
    fileName: String?,
    onPickFile: () -> Unit,
    onDismiss: () -> Unit,
    onSave: (String, String, Int?) -> Unit
) {
    var name by remember(existing) { mutableStateOf(existing?.name.orEmpty()) }
    var description by remember(existing) { mutableStateOf(existing?.description.orEmpty()) }
    var folderId by remember(existing, initialFolderId) {
        mutableStateOf(if (existing != null) existing.containingFolder else initialFolderId)
    }
    var folderMenu by remember { mutableStateOf(false) }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(if (existing == null) "Datei hochladen" else "Dokument bearbeiten") },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                OutlinedTextField(name, { name = it }, label = { Text("Name") }, singleLine = true)
                OutlinedTextField(description, { description = it }, label = { Text("Beschreibung") }, singleLine = true)
                if (existing == null) {
                    TextButton(onClick = onPickFile) { Text(fileName ?: "Datei auswählen") }
                    Box {
                        TextButton(onClick = { folderMenu = true }) { Text("Zielordner: ${folderId?.let { id -> folders.firstOrNull { it.id == id }?.name ?: "Ordner #$id" } ?: "Hauptordner"}") }
                        DropdownMenu(folderMenu, onDismissRequest = { folderMenu = false }) {
                            DropdownMenuItem(text = { Text("Hauptordner") }, onClick = { folderId = null; folderMenu = false })
                            folders.forEach { folder ->
                                DropdownMenuItem(text = { Text(folderPath(folder, folders)) }, onClick = { folderId = folder.id; folderMenu = false })
                            }
                        }
                    }
                    Text("PDF, DOCX, XLSX, PPTX oder TXT · maximal 15 MB", style = MaterialTheme.typography.bodySmall)
                }
            }
        },
        confirmButton = {
            TextButton(onClick = { onSave(name.trim(), description.trim(), folderId) },
                enabled = name.isNotBlank() && description.isNotBlank() && (existing != null || fileName != null)) { Text("Speichern") }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } }
    )
}

@Composable
private fun LinearProgress() {
    androidx.compose.material3.LinearProgressIndicator(Modifier.fillMaxWidth().padding(vertical = 6.dp))
}

private fun authError(error: Exception): String = when (error) {
    is ApiFailure -> when (error.status) {
        401 -> "Benutzername oder Passwort ist falsch."
        409 -> "Benutzername oder E-Mail-Adresse existiert bereits."
        else -> "Anmeldung fehlgeschlagen (${error.status})."
    }
    else -> "Backend nicht erreichbar. Prüfe die API-Adresse und ob Docker Compose läuft."
}

private fun apiError(error: Exception): String = when (error) {
    is ApiFailure -> when (error.status) {
        400 -> error.message ?: "Ungültige Eingabe."
        401 -> "Sitzung abgelaufen. Bitte erneut anmelden."
        404 -> "Dokument oder Zielordner wurde nicht gefunden."
        409 -> "Ein Eintrag mit diesen Angaben existiert bereits."
        413 -> "Die Datei darf höchstens 15 MB groß sein."
        else -> "Anfrage fehlgeschlagen (${error.status})."
    }
    else -> error.message ?: "Backend nicht erreichbar."
}

private fun folderName(folders: List<DmsFolder>, id: Int?): String =
    if (id == null) "Hauptordner" else folders.firstOrNull { it.id == id }?.name ?: "Ordner #$id"

private fun folderPath(folder: DmsFolder, folders: List<DmsFolder>): String {
    val names = mutableListOf(folder.name)
    var parentId = folder.containingFolder
    var remaining = folders.size
    while (parentId != null && remaining-- > 0) {
        val parent = folders.firstOrNull { it.id == parentId } ?: break
        names.add(0, parent.name)
        parentId = parent.containingFolder
    }
    return names.joinToString(" / ")
}

private fun formatSize(bytes: Long): String = when {
    bytes < 1024 -> "$bytes Bytes"
    bytes < 1024 * 1024 -> "${"%.1f".format(bytes / 1024.0)} KB"
    else -> "${"%.1f".format(bytes / (1024.0 * 1024.0))} MB"
}
