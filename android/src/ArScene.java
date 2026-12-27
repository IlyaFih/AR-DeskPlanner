package ru.deskplanner.ar;

import android.opengl.GLES11Ext;
import android.opengl.GLSurfaceView;
import android.opengl.Matrix;
import static android.opengl.GLES20.*;
import com.google.ar.core.*;
import java.util.Arrays;
import java.nio.*;
import javax.microedition.khronos.egl.EGLConfig;
import javax.microedition.khronos.opengles.GL10;

/** Camera passthrough and one shared floor anchor. Only the GL thread touches a Frame. */
final class ArScene implements GLSurfaceView.Renderer {
    volatile Session session;
    volatile String latest="null";
    volatile boolean place,reset;
    private final MainActivity owner;
    private final FloatBuffer quad=buffer(), uv=buffer();
    private final float[] projection=new float[16],view=new float[16],model=new float[16],
                          pv=new float[16], mvp=new float[16];
    private int width,height,texture,program,position,texcoord;
    private static final int EXTERNAL=GLES11Ext.GL_TEXTURE_EXTERNAL_OES;
    private Anchor anchor;
    private boolean failed;

    ArScene(MainActivity owner) {
        this.owner=owner;
        quad.put(new float[]{-1,-1,1,-1,-1,1,1,1}).rewind();
    }
    private static FloatBuffer buffer() {
        return ByteBuffer.allocateDirect(32).order(ByteOrder.nativeOrder()).asFloatBuffer();
    }
    private static int shader(int type,String text) {
        int shader=glCreateShader(type);
        glShaderSource(shader,text);
        glCompileShader(shader);
        return shader;
    }
    @Override public void onSurfaceCreated(GL10 unused,EGLConfig config) {
        int[] id=new int[1];
        glGenTextures(1,id,0);
        texture=id[0];
        glBindTexture(EXTERNAL,texture);
        glTexParameteri(EXTERNAL,GL_TEXTURE_MIN_FILTER,GL_LINEAR);
        glTexParameteri(EXTERNAL,GL_TEXTURE_MAG_FILTER,GL_LINEAR);
        glTexParameteri(EXTERNAL,GL_TEXTURE_WRAP_S,GL_CLAMP_TO_EDGE);
        glTexParameteri(EXTERNAL,GL_TEXTURE_WRAP_T,GL_CLAMP_TO_EDGE);
        program=glCreateProgram();
        int vs=shader(GL_VERTEX_SHADER,"attribute vec2 p,t; varying vec2 uv; void main(){uv=t;gl_Position=vec4(p,0.,1.);}");
        int fs=shader(GL_FRAGMENT_SHADER,"#extension GL_OES_EGL_image_external : require\nprecision mediump float; uniform samplerExternalOES image; varying vec2 uv;void main(){gl_FragColor=texture2D(image,uv);}");
        glAttachShader(program,vs); glAttachShader(program,fs);
        glLinkProgram(program);
        glDeleteShader(vs); glDeleteShader(fs);
        int[] ok=new int[1]; glGetProgramiv(program,GL_LINK_STATUS,ok,0);
        if(ok[0]==0) { owner.runOnUiThread(() -> owner.fail("Невозможно вывести изображение камеры.")); return; }
        position=glGetAttribLocation(program,"p");
        texcoord=glGetAttribLocation(program,"t");
        glDisable(GL_DEPTH_TEST);
    }
    @Override public void onSurfaceChanged(GL10 gl,int w,int h) {
        width=w; height=h;
        glViewport(0,0,w,h);
    }
    private void background(Frame frame) {
        if (frame.getTimestamp()==0) return;
        quad.rewind(); uv.rewind();
        frame.transformCoordinates2d(Coordinates2d.OPENGL_NORMALIZED_DEVICE_COORDINATES,
                                    quad, Coordinates2d.TEXTURE_NORMALIZED,uv);
        quad.rewind(); uv.rewind();
        glUseProgram(program);
        glActiveTexture(GL_TEXTURE0);
        glBindTexture(EXTERNAL,texture);
        glVertexAttribPointer(position,2,GL_FLOAT,false,0,quad);
        glVertexAttribPointer(texcoord,2,GL_FLOAT,false,0,uv);
        glEnableVertexAttribArray(position); glEnableVertexAttribArray(texcoord);
        glDrawArrays(GL_TRIANGLE_STRIP,0,4);
    }
    private HitResult floor(Frame frame) {
        for (HitResult hit:frame.hitTest(width*.5f,height*.5f)) {
            if (!(hit.getTrackable() instanceof Plane)) continue;
            Plane p=(Plane)hit.getTrackable();
            if (p.getTrackingState()==TrackingState.TRACKING &&
                p.getType()==Plane.Type.HORIZONTAL_UPWARD_FACING && p.isPoseInPolygon(hit.getHitPose()))
                return hit;
        }
        return null;
    }
    @Override public void onDrawFrame(GL10 unused) {
        glClear(GL_COLOR_BUFFER_BIT);
        Session ar=session;
        if (ar==null || width==0) return;
        try {
            ar.setDisplayGeometry(owner.getWindowManager().getDefaultDisplay().getRotation(),width,height);
            ar.setCameraTextureName(texture);
            Frame frame=ar.update();
            background(frame);
            failed=false;
            if (reset) {
                reset=false; place=false;
                if (anchor!=null) anchor.detach();
                anchor=null;
            }
            Camera camera=frame.getCamera();
            boolean lock=place;
            place=false;
            if (camera.getTrackingState()!=TrackingState.TRACKING) {
                latest="{\"status\":\"paused\"}"; return;
            }
            if (anchor!=null && anchor.getTrackingState()==TrackingState.STOPPED) {
                anchor.detach(); anchor=null;
            }
            Pose pose;
            if (anchor==null) {
                HitResult hit=floor(frame);
                if (hit==null) { latest="{\"status\":\"scan\"}"; return; }
                Pose center=hit.getHitPose(), eye=camera.getPose();
                float yaw=(float)Math.atan2(eye.tx()-center.tx(),eye.tz()-center.tz());
                pose=center.extractTranslation().compose(Pose.makeRotation(0f,(float)Math.sin(yaw/2),0f,(float)Math.cos(yaw/2)));
                if (lock) anchor=((Plane)hit.getTrackable()).createAnchor(pose);
            } else {
                if (anchor.getTrackingState()!=TrackingState.TRACKING) {
                    latest="{\"status\":\"paused\"}"; return;
                }
                pose=anchor.getPose();
            }
            pose.toMatrix(model,0);
            Matrix.translateM(model,0,0,.75f,0);
            camera.getProjectionMatrix(projection,0,.035f,25f);
            camera.getViewMatrix(view,0);
            Matrix.multiplyMM(pv,0,projection,0,view,0);
            Matrix.multiplyMM(mvp,0,pv,0,model,0);
            latest="{\"status\":\""+(anchor==null?"ready":"placed")+"\",\"m\":"+Arrays.toString(mvp)+",\"frame\":"+frame.getTimestamp()+"}";
        } catch (Exception e) {
            if(!failed) {
                failed=true;
                owner.runOnUiThread(() -> owner.fail("Сеанс AR прерван. "+e.getClass().getSimpleName()));
            }
        }
    }
}
