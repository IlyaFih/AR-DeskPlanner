package ru.deskplanner.ar;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.net.Uri;
import android.opengl.GLSurfaceView;
import android.os.Bundle;
import android.view.View;
import android.view.WindowManager;
import android.webkit.*;
import android.widget.FrameLayout;
import com.google.ar.core.*;
import java.io.ByteArrayInputStream;
import java.io.IOException;
import org.json.JSONObject;

/** Only the local editor can access the bridge. No network permission. */
public final class MainActivity extends Activity {
    private static final String ORIGIN = "https://appassets.androidplatform.net/";
    private GLSurfaceView camera;
    private WebView editor;
    private ArScene scene;
    private Session session;
    private boolean running, wantsAR, installPrompted, resumed;

    @Override public void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        immersive();
        FrameLayout root = new FrameLayout(this);
        camera = new GLSurfaceView(this);
        camera.setEGLContextClientVersion(2);
        camera.setPreserveEGLContextOnPause(true);
        scene = new ArScene(this);
        camera.setRenderer(scene);
        camera.setRenderMode(GLSurfaceView.RENDERMODE_WHEN_DIRTY);
        root.addView(camera);
        editor = new WebView(this);
        editor.setBackgroundColor(Color.TRANSPARENT);
        editor.setOverScrollMode(View.OVER_SCROLL_NEVER);
        WebSettings s = editor.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setMediaPlaybackRequiresUserGesture(true);
        s.setCacheMode(WebSettings.LOAD_NO_CACHE);
        editor.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView w, WebResourceRequest r) {
                if ("https://policies.google.com/privacy".equals(r.getUrl().toString())) {
                    try { startActivity(new Intent(Intent.ACTION_VIEW, r.getUrl())); }
                    catch (android.content.ActivityNotFoundException ignored) {}
                }
                return true;
            }
            @Override public WebResourceResponse shouldInterceptRequest(WebView w, WebResourceRequest r) {
                Uri u = r.getUrl();
                String file = u.getLastPathSegment();
                if (file != null && (ORIGIN + file).equals(u.toString()) &&
                    file.matches("[a-z]+\\.(js|html|css)")) {
                    String mime = file.endsWith(".html") ? "text/html" :
                                  file.endsWith(".js") ? "application/javascript" : "text/css";
                    try { return new WebResourceResponse(mime,"UTF-8",getAssets().open(file)); }
                    catch (IOException ignored) {}
                }
                return new WebResourceResponse("text/plain","UTF-8",new ByteArrayInputStream(new byte[0]));
            }
        });
        editor.addJavascriptInterface(new Bridge(),"DeskAR");
        root.addView(editor);
        setContentView(root);
        editor.loadUrl(ORIGIN+"index.html");
    }
    private void immersive() {
        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_FULLSCREEN |
            View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY |
            View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN |
            View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
    }
    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if (focused) immersive();
    }
    private final class Bridge {
        @JavascriptInterface public String frame() { return scene.latest; }
        @JavascriptInterface public void start() {
            runOnUiThread(() -> { wantsAR=true; startCamera(); });
        }
        @JavascriptInterface public void stop() {
            runOnUiThread(() -> { wantsAR=false; stopCamera(); scene.reset=true; });
        }
        @JavascriptInterface public void place() { scene.place=true; }
        @JavascriptInterface public void reset() { scene.reset=true; }
    }
    private void startCamera() {
        if (!resumed || !wantsAR || running) return;
        try {
            if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
                requestPermissions(new String[]{Manifest.permission.CAMERA},7);
                return;
            }
            if (session == null) {
                if (ArCoreApk.getInstance().requestInstall(this,!installPrompted)
                        == ArCoreApk.InstallStatus.INSTALL_REQUESTED) {
                    installPrompted = true;
                    return;
                }
                session = new Session(this);
                Config config = new Config(session);
                config.setPlaneFindingMode(Config.PlaneFindingMode.HORIZONTAL);
                config.setFocusMode(Config.FocusMode.AUTO);
                session.configure(config);
            }
            session.resume();
            scene.session=session;
            camera.onResume();
            camera.setRenderMode(GLSurfaceView.RENDERMODE_CONTINUOUSLY);
            running=true;
        } catch (Exception | LinkageError e) {
            fail("Не удалось открыть AR. Проверьте поддержку ARCore, сервисы Google Play для AR и доступ к камере. " + e.getClass().getSimpleName());
        }
    }
    void fail(String message) {
        wantsAR=false;
        stopCamera();
        editor.evaluateJavascript("window.arError && arError("+JSONObject.quote(message)+")",null);
    }
    @Override public void onRequestPermissionsResult(int code,String[] p,int[] result) {
        super.onRequestPermissionsResult(code,p,result);
        if (code!=7 || !wantsAR) return;
        if (result.length>0 && result[0]==PackageManager.PERMISSION_GRANTED) startCamera();
        else fail("Чтобы увидеть стол в комнате, разрешите доступ к камере в настройках Android.");
    }
    private void stopCamera() {
        if (running) {
            camera.setRenderMode(GLSurfaceView.RENDERMODE_WHEN_DIRTY);
            camera.onPause();
            scene.session=null;
            session.pause();
            running=false;
        }
        scene.latest="null";
    }
    @Override protected void onPause() {
        resumed=false;
        stopCamera();
        editor.onPause();
        super.onPause();
    }
    @Override protected void onResume() {
        super.onResume();
        resumed=true;
        editor.onResume();
        startCamera();
    }
    @Override protected void onDestroy() {
        stopCamera();
        editor.destroy();
        if (session!=null) {
            Session old=session;
            new Thread(old::close,"CloseAR").start();
        }
        super.onDestroy();
    }
}
