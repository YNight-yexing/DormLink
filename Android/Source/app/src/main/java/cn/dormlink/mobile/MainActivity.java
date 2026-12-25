package cn.dormlink.mobile;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.webkit.*;
import org.json.JSONObject;
import org.json.JSONArray;
import android.util.Base64;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.net.SocketTimeoutException;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashSet;
import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class MainActivity extends Activity {
    private final String entry = "file:///android_asset/index.html";
    private final ExecutorService network = Executors.newFixedThreadPool(3);
    private WebView web;
    private ValueCallback<Uri[]> picker;
    private byte[] document;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        web = new WebView(this);
        web.getSettings().setJavaScriptEnabled(true);
        web.getSettings().setDomStorageEnabled(true);
        web.getSettings().setAllowFileAccess(false);
        web.getSettings().setAllowContentAccess(false);
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                return true;
            }
            @Override public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                Uri uri = request.getUrl();
                if ("file".equals(uri.getScheme()) && uri.getPath() != null && uri.getPath().startsWith("/android_asset/")) return null;
                return new WebResourceResponse("text/plain", "UTF-8", null);
            }
        });
        web.setWebChromeClient(new WebChromeClient() {
            @Override public boolean onShowFileChooser(WebView view, ValueCallback<Uri[]> callback, FileChooserParams params) {
                if (picker != null) picker.onReceiveValue(null);
                picker = callback;
                try { startActivityForResult(params.createIntent(), 42); }
                catch (RuntimeException error) { picker = null; callback.onReceiveValue(null); }
                return true;
            }
        });
        web.addJavascriptInterface(new Bridge(), "DormLinkNative");
        setContentView(web);
        web.loadUrl(entry);
    }

    @Override protected void onActivityResult(int code, int result, Intent data) {
        super.onActivityResult(code, result, data);
        if (code == 43) {
            byte[] bytes = document;
            document = null;
            if (result == RESULT_OK && data != null && data.getData() != null && bytes != null)
                network.execute(() -> {
                    try (java.io.OutputStream out = getContentResolver().openOutputStream(data.getData(), "wt")) {
                        if (out == null) throw new java.io.IOException("无法打开保存位置");
                        out.write(bytes);
                        toast("文件已保存");
                    } catch (Exception error) { toast("保存失败：" + error.getMessage()); }
                });
            return;
        }
        if (code != 42 || picker == null) return;
        Uri[] files = WebChromeClient.FileChooserParams.parseResult(result, data);
        if (result == RESULT_OK && data != null && data.getClipData() != null) {
            files = new Uri[data.getClipData().getItemCount()];
            for (int i = 0; i < files.length; i++) files[i] = data.getClipData().getItemAt(i).getUri();
        }
        picker.onReceiveValue(files);
        picker = null;
    }

    @Override protected void onDestroy() {
        network.shutdownNow();
        web.destroy();
        super.onDestroy();
    }

    @Override public void onBackPressed() {
        web.evaluateJavascript("window.handleAndroidBack && window.handleAndroidBack()", handled -> {
            if (!"true".equals(handled) && !isFinishing()) super.onBackPressed();
        });
    }

    private final class Bridge {
        @JavascriptInterface public void discover(int key) {
            network.execute(() -> {
                final LinkedHashSet<String> servers = new LinkedHashSet<>();
                String nonce = UUID.randomUUID().toString().replace("-", "");
                byte[] query = ("DORMLINK_DISCOVER " + nonce).getBytes(StandardCharsets.US_ASCII);
                try (DatagramSocket socket = new DatagramSocket()) {
                    socket.setBroadcast(true);
                    LinkedHashSet<InetAddress> targets = new LinkedHashSet<>();
                    targets.add(InetAddress.getByName("255.255.255.255"));
                    java.util.Enumeration<NetworkInterface> interfaces = NetworkInterface.getNetworkInterfaces();
                    while (interfaces != null && interfaces.hasMoreElements())
                        for (java.net.InterfaceAddress address : interfaces.nextElement().getInterfaceAddresses())
                            if (address.getBroadcast() != null) targets.add(address.getBroadcast());
                    for (InetAddress target : targets) {
                        try { socket.send(new DatagramPacket(query, query.length, target, 5079)); }
                        catch (java.io.IOException ignored) { }
                    }
                    long end = android.os.SystemClock.elapsedRealtime() + 1800;
                    while (android.os.SystemClock.elapsedRealtime() < end) {
                        socket.setSoTimeout((int)Math.max(1, end - android.os.SystemClock.elapsedRealtime()));
                        DatagramPacket reply = new DatagramPacket(new byte[100], 100);
                        try { socket.receive(reply); } catch (SocketTimeoutException expired) { break; }
                        String message = new String(reply.getData(), 0, reply.getLength(), StandardCharsets.US_ASCII);
                        if (reply.getPort() == 5079 && message.equals("DORMLINK_READY " + nonce))
                            servers.add("http://" + reply.getAddress().getHostAddress() + ":5079");
                    }
                } catch (Exception ignored) { }
                reply(key, 200, new JSONArray(servers).toString());
            });
        }
        @JavascriptInterface public String importWorkbook(String encoded) {
            try { return Workbook.importDorms(Base64.decode(encoded, Base64.DEFAULT)).toString(); }
            catch (Exception error) {
                return "{\"error\":" + JSONObject.quote(error.getMessage()) + "}";
            }
        }

        @JavascriptInterface public void saveWorkbook(String accounts) {
            network.execute(() -> {
                try {
                    final boolean template = accounts.isEmpty();
                    byte[] bytes;
                    if (template) {
                        try (InputStream input = getAssets().open("dorm-template.xlsx")) { bytes = readBytes(input); }
                    } else bytes = Workbook.exportAccounts(new JSONArray(accounts));
                    runOnUiThread(() -> {
                        if (isDestroyed() || document != null) return;
                        document = bytes;
                        Intent intent = new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                            .setType("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
                            .putExtra(Intent.EXTRA_TITLE, template ? "宿舍批量导入模板.xlsx" : "学生账号信息.xlsx");
                        try { startActivityForResult(intent, 43); }
                        catch (RuntimeException error) { document = null; toast("无法打开文件保存器"); }
                    });
                } catch (Exception error) { toast("生成文件失败：" + error.getMessage()); }
            });
        }
        @JavascriptInterface public void openLink(String link) {
            Uri uri = Uri.parse(link);
            if ("https".equals(uri.getScheme()) || "http".equals(uri.getScheme()))
                runOnUiThread(() -> { try { startActivity(new Intent(Intent.ACTION_VIEW, uri)); } catch (RuntimeException ignored) { } });
        }
        @JavascriptInterface public void request(int key, String address, String path, String method, String user, String body) {
            network.execute(() -> {
                HttpURLConnection connection = null;
                int status = 0;
                String response;
                try {
                    URL url = new URL(address + path);
                    if (!url.getProtocol().equals("http") && !url.getProtocol().equals("https")) throw new IllegalArgumentException("地址需要以 http:// 或 https:// 开头");
                    if (!path.startsWith("/api/")) throw new IllegalArgumentException("无效接口路径");
                    connection = (HttpURLConnection) url.openConnection();
                    connection.setInstanceFollowRedirects(false);
                    connection.setConnectTimeout(8000);
                    connection.setReadTimeout(60000);
                    connection.setRequestMethod(method);
                    connection.setRequestProperty("Accept", "application/json");
                    if (!user.isEmpty()) connection.setRequestProperty("X-DormLink-UserId", user);
                    if (!body.isEmpty()) {
                        byte[] bytes = body.getBytes(StandardCharsets.UTF_8);
                        connection.setDoOutput(true);
                        connection.setRequestProperty("Content-Type", "application/json; charset=utf-8");
                        connection.setFixedLengthStreamingMode(bytes.length);
                        try (java.io.OutputStream output = connection.getOutputStream()) { output.write(bytes); }
                    }
                    status = connection.getResponseCode();
                    try (InputStream input = status >= 400 ? connection.getErrorStream() : connection.getInputStream()) {
                        response = input == null ? "" : new String(readBytes(input), StandardCharsets.UTF_8);
                    }
                } catch (Exception error) { response = error.getMessage() == null ? "连接失败" : error.getMessage(); }
                finally { if (connection != null) connection.disconnect(); }
                reply(key, status, response);
            });
        }
    }

    private void reply(int key, int result, String response) {
        final String payload = JSONObject.quote(response);
        runOnUiThread(() -> { if (!isDestroyed()) web.evaluateJavascript("window.finishRequest(" + key + "," + result + "," + payload + ")", null); });
    }

    private void toast(String message) {
        runOnUiThread(() -> { if (!isDestroyed()) android.widget.Toast.makeText(this, message, android.widget.Toast.LENGTH_LONG).show(); });
    }

    private static byte[] readBytes(InputStream input) throws java.io.IOException {
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        byte[] chunk = new byte[16384];
        for (int count; (count = input.read(chunk)) != -1;) output.write(chunk, 0, count);
        return output.toByteArray();
    }
}
