using System;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Develops the HDR scene before Godot's own post processing: vignette, exposure, contrast around mid grey in a log
    /// space, colour filter, split toning, saturation and the ACES filmic curve. The result is display-linear, so the
    /// environment must use the Linear tonemapper with exposure 1 (its glow then works on the developed image).
    /// Forward+ only: the compute shader writes the RGBA16F colour buffer in place, with MSAA on the resolved one. Ask for
    /// it as <c>GetColorLayer(view, false)</c>: without the second argument the call gives the multisampled buffer, which
    /// no shader can write (the process dies), and MSAA looked impossible for that.
    /// </summary>
    public partial class FilmicGradeEffect : CompositorEffect
    {
        private const int Floats = 20;

        private readonly string _shaderPath;
        private RenderingDevice _rd;
        private Rid _shader;
        private Rid _pipeline;

        // replaced whole by Set() on the main thread, read on the render thread
        private volatile float[] _push;

        /// <summary>Compute-shader grading requires Forward+ (Mobile's colour buffer lacks TEXTURE_USAGE_STORAGE_BIT).</summary>
        public static bool IsSupported =>
            string.Equals(RenderingServer.GetCurrentRenderingMethod(), "forward_plus", StringComparison.OrdinalIgnoreCase);

        public FilmicGradeEffect() : this("res://Shaders/filmic_grade.glsl") { }

        public FilmicGradeEffect(string shaderPath)
        {
            _shaderPath = shaderPath;
            EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
            AccessResolvedColor = true;
            Set(0f, 0f, 0f, 0f, Colors.White, new Color(0.5f, 0.5f, 0.5f), new Color(0.5f, 0.5f, 0.5f), 0f, 0.4f);
            if (!IsSupported)
            {
                Enabled = false;
                return;
            }
            RenderingServer.CallOnRenderThread(Callable.From(Build));
        }

        /// <param name="exposureEv">Stops added to the scene before grading.</param>
        /// <param name="contrast">-100..100.</param>
        /// <param name="saturation">-100..100.</param>
        /// <param name="balance">Split toning balance, -100..100.</param>
        /// <param name="filterLinear">Colour filter, already linear.</param>
        /// <param name="shadows">Split toning colour of the shadows, in gamma space; mid grey leaves them alone.</param>
        /// <param name="highlights">Split toning colour of the highlights, in gamma space.</param>
        public void Set(float exposureEv, float contrast, float saturation, float balance, Color filterLinear,
            Color shadows, Color highlights, float vignetteIntensity, float vignetteSmoothness)
        {
            var push = new float[Floats];
            push[4] = Mathf.Pow(2f, exposureEv);
            push[5] = 1f + contrast / 100f;
            push[6] = 1f + saturation / 100f;
            push[7] = balance / 100f;
            push[8] = filterLinear.R;
            push[9] = filterLinear.G;
            push[10] = filterLinear.B;
            push[11] = vignetteIntensity;
            push[12] = shadows.R;
            push[13] = shadows.G;
            push[14] = shadows.B;
            push[15] = vignetteSmoothness;
            push[16] = highlights.R;
            push[17] = highlights.G;
            push[18] = highlights.B;
            _push = push;
        }

        private void Build()
        {
            _rd = RenderingServer.GetRenderingDevice();
            if (_rd == null) return;
            var file = ResourceLoader.Load<RDShaderFile>(_shaderPath);
            if (file == null)
            {
                GD.PushError($"FilmicGradeEffect: no compute shader at {_shaderPath}");
                return;
            }
            RDShaderSpirV spirv = file.GetSpirV();
            if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
            {
                GD.PushError($"FilmicGradeEffect: {spirv.CompileErrorCompute}");
                return;
            }
            _shader = _rd.ShaderCreateFromSpirV(spirv);
            if (_shader.IsValid) _pipeline = _rd.ComputePipelineCreate(_shader);
        }

        /// <summary>
        /// Frees the shader. Call when the owner leaves the tree: at exit the engine reports the shader as leaked before
        /// this resource is deleted.
        /// </summary>
        public void Release()
        {
            Enabled = false;
            RenderingServer.CallOnRenderThread(Callable.From(FreeShader));
        }

        private void FreeShader()
        {
            if (_rd != null && _shader.IsValid) _rd.FreeRid(_shader);   // the pipeline goes with it
            _shader = default;
            _pipeline = default;
        }

        public override void _Notification(int what)
        {
            if (what == NotificationPredelete) FreeShader();
        }

        public override void _RenderCallback(int effectCallbackType, RenderData renderData)
        {
            if (_rd == null || !_pipeline.IsValid) return;
            // let go of the buffers at once: kept until the garbage collector, they outlive their view and are then freed
            // off the render thread (errors and a crash on the way out of the game)
            using RenderSceneBuffers held = renderData.GetRenderSceneBuffers();
            if (held is not RenderSceneBuffersRD buffers) return;
            Vector2I size = buffers.GetInternalSize();
            if (size.X <= 0 || size.Y <= 0) return;

            var push = (float[])_push.Clone();
            push[0] = size.X;
            push[1] = size.Y;
            var bytes = new byte[Floats * sizeof(float)];
            Buffer.BlockCopy(push, 0, bytes, 0, bytes.Length);

            uint views = buffers.GetViewCount();
            for (uint view = 0; view < views; view++)
            {
                using var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 0 };
                uniform.AddId(buffers.GetColorLayer(view, false));
                Rid set = UniformSetCacheRD.GetCache(_shader, 0, new Godot.Collections.Array<RDUniform> { uniform });
                if (!set.IsValid) continue;   // a buffer that cannot be written: dispatching without it kills the process

                long list = _rd.ComputeListBegin();
                _rd.ComputeListBindComputePipeline(list, _pipeline);
                _rd.ComputeListBindUniformSet(list, set, 0);
                _rd.ComputeListSetPushConstant(list, bytes, (uint)bytes.Length);
                _rd.ComputeListDispatch(list, (uint)((size.X + 7) / 8), (uint)((size.Y + 7) / 8), 1);
                _rd.ComputeListEnd();
            }
        }
    }
}
