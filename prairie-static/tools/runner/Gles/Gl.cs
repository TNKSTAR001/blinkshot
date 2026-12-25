using System.Runtime.InteropServices;

namespace PrairieStatic.Runner.Gles;

/// <summary>OpenGL ES 3.2 entry points the runner uses, with the names of the specification. All signatures are blittable, so they need no marshalling stubs.</summary>
public static unsafe class Gl
{
    const string Lib = NativeNames.Gl;
#pragma warning disable format
    // --- errors, strings, limits
    public const uint NO_ERROR = 0, INVALID_ENUM = 0x0500, INVALID_VALUE = 0x0501, INVALID_OPERATION = 0x0502, OUT_OF_MEMORY = 0x0505, INVALID_FRAMEBUFFER_OPERATION = 0x0506;
    public const uint VENDOR = 0x1F00, RENDERER = 0x1F01, VERSION = 0x1F02, NUM_EXTENSIONS = 0x821D, EXTENSIONS = 0x1F03, MAX_TEXTURE_SIZE = 0x0D33, MAX_UNIFORM_BLOCK_SIZE = 0x8A30, UNIFORM_BUFFER_OFFSET_ALIGNMENT = 0x8A34, MAX_TEXTURE_IMAGE_UNITS = 0x8872, MAX_SAMPLES = 0x8D57,
        MAX_TEXTURE_MAX_ANISOTROPY = 0x84FF, NUM_PROGRAM_BINARY_FORMATS = 0x87FE, MAX_VERTEX_UNIFORM_BLOCKS = 0x8A2B, MAX_FRAGMENT_UNIFORM_BLOCKS = 0x8A2D, MAX_COMBINED_TEXTURE_IMAGE_UNITS = 0x8B4D;
    [DllImport(Lib)] public static extern uint glGetError();
    [DllImport(Lib)] public static extern byte* glGetString(uint name);
    [DllImport(Lib)] public static extern byte* glGetStringi(uint name, uint index);
    [DllImport(Lib)] public static extern void glGetIntegerv(uint name, int* data);
    [DllImport(Lib)] public static extern void glGetFloatv(uint name, float* data);

    // --- fixed state
    public const uint BLEND = 0x0BE2, CULL_FACE = 0x0B44, DEPTH_TEST = 0x0B71, SCISSOR_TEST = 0x0C11, STENCIL_TEST = 0x0B90, POLYGON_OFFSET_FILL = 0x8037, DITHER = 0x0BD0, SAMPLE_ALPHA_TO_COVERAGE = 0x809E, DEBUG_OUTPUT = 0x92E0, DEBUG_OUTPUT_SYNCHRONOUS = 0x8242;
    public const uint FRONT = 0x0404, BACK = 0x0405, CW = 0x0900, CCW = 0x0901;
    public const uint NEVER = 0x0200, LESS = 0x0201, EQUAL = 0x0202, LEQUAL = 0x0203, GREATER = 0x0204, NOTEQUAL = 0x0205, GEQUAL = 0x0206, ALWAYS = 0x0207;
    public const uint ZERO = 0, ONE = 1, SRC_COLOR = 0x0300, ONE_MINUS_SRC_COLOR = 0x0301, SRC_ALPHA = 0x0302, ONE_MINUS_SRC_ALPHA = 0x0303, DST_ALPHA = 0x0304, ONE_MINUS_DST_ALPHA = 0x0305, DST_COLOR = 0x0306, ONE_MINUS_DST_COLOR = 0x0307, SRC_ALPHA_SATURATE = 0x0308;
    public const uint FUNC_ADD = 0x8006, MIN = 0x8007, MAX = 0x8008, FUNC_SUBTRACT = 0x800A, FUNC_REVERSE_SUBTRACT = 0x800B;
    [DllImport(Lib)] public static extern void glEnable(uint cap);
    [DllImport(Lib)] public static extern void glDisable(uint cap);
    [DllImport(Lib)] public static extern void glEnablei(uint cap, uint index);
    [DllImport(Lib)] public static extern void glDisablei(uint cap, uint index);
    [DllImport(Lib)] public static extern void glViewport(int x, int y, int width, int height);
    [DllImport(Lib)] public static extern void glScissor(int x, int y, int width, int height);
    [DllImport(Lib)] public static extern void glColorMask(byte r, byte g, byte b, byte a);
    [DllImport(Lib)] public static extern void glColorMaski(uint index, byte r, byte g, byte b, byte a);
    [DllImport(Lib)] public static extern void glDepthMask(byte flag);
    [DllImport(Lib)] public static extern void glDepthFunc(uint func);
    [DllImport(Lib)] public static extern void glCullFace(uint mode);
    [DllImport(Lib)] public static extern void glFrontFace(uint mode);
    [DllImport(Lib)] public static extern void glPolygonOffset(float factor, float units);
    [DllImport(Lib)] public static extern void glBlendFuncSeparate(uint srcRgb, uint dstRgb, uint srcAlpha, uint dstAlpha);
    [DllImport(Lib)] public static extern void glBlendEquationSeparate(uint rgb, uint alpha);
    [DllImport(Lib)] public static extern void glBlendFuncSeparatei(uint buf, uint srcRgb, uint dstRgb, uint srcAlpha, uint dstAlpha);
    [DllImport(Lib)] public static extern void glBlendEquationSeparatei(uint buf, uint rgb, uint alpha);

    // --- textures
    public const uint TEXTURE0 = 0x84C0, TEXTURE_2D = 0x0DE1, TEXTURE_3D = 0x806F, TEXTURE_2D_ARRAY = 0x8C1A, TEXTURE_CUBE_MAP = 0x8513, TEXTURE_2D_MULTISAMPLE = 0x9100;
    public const uint TEXTURE_MAG_FILTER = 0x2800, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803, TEXTURE_WRAP_R = 0x8072, TEXTURE_BASE_LEVEL = 0x813C, TEXTURE_MAX_LEVEL = 0x813D, TEXTURE_COMPARE_MODE = 0x884C, TEXTURE_COMPARE_FUNC = 0x884D, COMPARE_REF_TO_TEXTURE = 0x884E,
        TEXTURE_SWIZZLE_R = 0x8E42, TEXTURE_SWIZZLE_G = 0x8E43, TEXTURE_SWIZZLE_B = 0x8E44, TEXTURE_SWIZZLE_A = 0x8E45, TEXTURE_MAX_ANISOTROPY = 0x84FE, TEXTURE_MIN_LOD = 0x813A, TEXTURE_MAX_LOD = 0x813B;
    public const int NEAREST = 0x2600, LINEAR = 0x2601, NEAREST_MIPMAP_NEAREST = 0x2700, LINEAR_MIPMAP_NEAREST = 0x2701, NEAREST_MIPMAP_LINEAR = 0x2702, LINEAR_MIPMAP_LINEAR = 0x2703, REPEAT = 0x2901, CLAMP_TO_EDGE = 0x812F, MIRRORED_REPEAT = 0x8370;
    public const uint RED = 0x1903, GREEN = 0x1904, BLUE = 0x1905, ALPHA = 0x1906, RGB = 0x1907, RGBA = 0x1908, RG = 0x8227, DEPTH_COMPONENT = 0x1902, DEPTH_STENCIL = 0x84F9, RED_INTEGER = 0x8D94, RGBA_INTEGER = 0x8D99;
    public const uint UNSIGNED_BYTE = 0x1401, BYTE = 0x1400, UNSIGNED_SHORT = 0x1403, SHORT = 0x1402, UNSIGNED_INT = 0x1405, INT = 0x1404, HALF_FLOAT = 0x140B, FLOAT = 0x1406, UNSIGNED_SHORT_5_6_5 = 0x8363, UNSIGNED_INT_2_10_10_10_REV = 0x8368, UNSIGNED_INT_10F_11F_11F_REV = 0x8C3B, UNSIGNED_INT_5_9_9_9_REV = 0x8C3E,
        UNSIGNED_INT_24_8 = 0x84FA, FLOAT_32_UNSIGNED_INT_24_8_REV = 0x8DAD;
    public const uint R8 = 0x8229, RG8 = 0x822B, RGB8 = 0x8051, RGBA8 = 0x8058, SRGB8 = 0x8C41, SRGB8_ALPHA8 = 0x8C43, RGB565 = 0x8D62, RGB10_A2 = 0x8059, RGB9_E5 = 0x8C3D, R16F = 0x822D, RG16F = 0x822F, RGBA16F = 0x881A, R32F = 0x822E, RG32F = 0x8230, RGBA32F = 0x8814, R11F_G11F_B10F = 0x8C3A,
        R16 = 0x822A, RG16 = 0x822C, RGBA16 = 0x805B, DEPTH_COMPONENT16 = 0x81A5, DEPTH_COMPONENT24 = 0x81A6, DEPTH24_STENCIL8 = 0x88F0, DEPTH_COMPONENT32F = 0x8CAC, DEPTH32F_STENCIL8 = 0x8CAD;
    public const uint UNPACK_ALIGNMENT = 0x0CF5, PACK_ALIGNMENT = 0x0D05, UNPACK_ROW_LENGTH = 0x0CF2;
    [DllImport(Lib)] public static extern void glGenTextures(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteTextures(int n, uint* ids);
    [DllImport(Lib)] public static extern void glActiveTexture(uint unit);
    [DllImport(Lib)] public static extern void glBindTexture(uint target, uint id);
    [DllImport(Lib)] public static extern void glTexStorage2D(uint target, int levels, uint format, int width, int height);
    [DllImport(Lib)] public static extern void glTexStorage3D(uint target, int levels, uint format, int width, int height, int depth);
    [DllImport(Lib)] public static extern void glTexStorage2DMultisample(uint target, int samples, uint format, int width, int height, byte fixedLocations);
    [DllImport(Lib)] public static extern void glTexSubImage2D(uint target, int level, int x, int y, int width, int height, uint format, uint type, void* pixels);
    [DllImport(Lib)] public static extern void glTexSubImage3D(uint target, int level, int x, int y, int z, int width, int height, int depth, uint format, uint type, void* pixels);
    [DllImport(Lib)] public static extern void glCompressedTexSubImage2D(uint target, int level, int x, int y, int width, int height, uint format, int size, void* data);
    [DllImport(Lib)] public static extern void glCompressedTexSubImage3D(uint target, int level, int x, int y, int z, int width, int height, int depth, uint format, int size, void* data);
    [DllImport(Lib)] public static extern void glTexParameteri(uint target, uint name, int value);
    [DllImport(Lib)] public static extern void glGenerateMipmap(uint target);
    [DllImport(Lib)] public static extern void glPixelStorei(uint name, int value);
    [DllImport(Lib)] public static extern void glCopyImageSubData(uint src, uint srcTarget, int srcLevel, int srcX, int srcY, int srcZ, uint dst, uint dstTarget, int dstLevel, int dstX, int dstY, int dstZ, int width, int height, int depth);
    [DllImport(Lib)] public static extern void glGenSamplers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteSamplers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glBindSampler(uint unit, uint sampler);
    [DllImport(Lib)] public static extern void glSamplerParameteri(uint sampler, uint name, int value);
    [DllImport(Lib)] public static extern void glSamplerParameterf(uint sampler, uint name, float value);

    // --- buffers and vertex input
    public const uint ARRAY_BUFFER = 0x8892, ELEMENT_ARRAY_BUFFER = 0x8893, UNIFORM_BUFFER = 0x8A11, COPY_READ_BUFFER = 0x8F36, COPY_WRITE_BUFFER = 0x8F37, PIXEL_PACK_BUFFER = 0x88EB, PIXEL_UNPACK_BUFFER = 0x88EC;
    public const uint STATIC_DRAW = 0x88E4, DYNAMIC_DRAW = 0x88E8, STREAM_DRAW = 0x88E0, STREAM_READ = 0x88E1, MAP_READ_BIT = 1, MAP_WRITE_BIT = 2, MAP_PERSISTENT_BIT = 0x40, MAP_COHERENT_BIT = 0x80;
    [DllImport(Lib)] public static extern void glGenBuffers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteBuffers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glBindBuffer(uint target, uint id);
    [DllImport(Lib)] public static extern void glBufferData(uint target, nint size, void* data, uint usage);
    [DllImport(Lib)] public static extern void glBufferSubData(uint target, nint offset, nint size, void* data);
    [DllImport(Lib)] public static extern void* glMapBufferRange(uint target, nint offset, nint length, uint access);
    [DllImport(Lib)] public static extern byte glUnmapBuffer(uint target);
    [DllImport(Lib)] public static extern void glBindBufferRange(uint target, uint index, uint buffer, nint offset, nint size);
    [DllImport(Lib)] public static extern void glGenVertexArrays(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteVertexArrays(int n, uint* ids);
    [DllImport(Lib)] public static extern void glBindVertexArray(uint id);
    [DllImport(Lib)] public static extern void glEnableVertexAttribArray(uint index);
    [DllImport(Lib)] public static extern void glDisableVertexAttribArray(uint index);
    [DllImport(Lib)] public static extern void glVertexAttribFormat(uint index, int size, uint type, byte normalized, uint offset);
    [DllImport(Lib)] public static extern void glVertexAttribIFormat(uint index, int size, uint type, uint offset);
    [DllImport(Lib)] public static extern void glVertexAttribBinding(uint index, uint binding);
    [DllImport(Lib)] public static extern void glBindVertexBuffer(uint binding, uint buffer, nint offset, int stride);
    [DllImport(Lib)] public static extern void glVertexBindingDivisor(uint binding, uint divisor);
    [DllImport(Lib)] public static extern void glVertexAttrib4f(uint index, float x, float y, float z, float w);
    [DllImport(Lib)] public static extern void glVertexAttribI4ui(uint index, uint x, uint y, uint z, uint w);

    // --- framebuffers
    public const uint FRAMEBUFFER = 0x8D40, READ_FRAMEBUFFER = 0x8CA8, DRAW_FRAMEBUFFER = 0x8CA9, RENDERBUFFER = 0x8D41, COLOR_ATTACHMENT0 = 0x8CE0, DEPTH_ATTACHMENT = 0x8D00, STENCIL_ATTACHMENT = 0x8D20, DEPTH_STENCIL_ATTACHMENT = 0x821A, FRAMEBUFFER_COMPLETE = 0x8CD5;
    public const uint COLOR_BUFFER_BIT = 0x4000, DEPTH_BUFFER_BIT = 0x100, STENCIL_BUFFER_BIT = 0x400, COLOR = 0x1800, DEPTH = 0x1801, STENCIL = 0x1802, NONE = 0;
    [DllImport(Lib)] public static extern void glGenFramebuffers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteFramebuffers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glBindFramebuffer(uint target, uint id);
    [DllImport(Lib)] public static extern void glFramebufferTexture2D(uint target, uint attachment, uint textarget, uint texture, int level);
    [DllImport(Lib)] public static extern void glFramebufferTextureLayer(uint target, uint attachment, uint texture, int level, int layer);
    [DllImport(Lib)] public static extern void glFramebufferRenderbuffer(uint target, uint attachment, uint renderbufferTarget, uint renderbuffer);
    [DllImport(Lib)] public static extern uint glCheckFramebufferStatus(uint target);
    [DllImport(Lib)] public static extern void glBlitFramebuffer(int sx0, int sy0, int sx1, int sy1, int dx0, int dy0, int dx1, int dy1, uint mask, uint filter);
    [DllImport(Lib)] public static extern void glInvalidateFramebuffer(uint target, int n, uint* attachments);
    [DllImport(Lib)] public static extern void glDrawBuffers(int n, uint* buffers);
    [DllImport(Lib)] public static extern void glReadBuffer(uint buffer);
    [DllImport(Lib)] public static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, void* data);
    [DllImport(Lib)] public static extern void glGenRenderbuffers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteRenderbuffers(int n, uint* ids);
    [DllImport(Lib)] public static extern void glBindRenderbuffer(uint target, uint id);
    [DllImport(Lib)] public static extern void glRenderbufferStorageMultisample(uint target, int samples, uint format, int width, int height);
    [DllImport(Lib)] public static extern void glClear(uint mask);
    [DllImport(Lib)] public static extern void glClearBufferfv(uint buffer, int drawBuffer, float* value);
    [DllImport(Lib)] public static extern void glClearBufferiv(uint buffer, int drawBuffer, int* value);
    [DllImport(Lib)] public static extern void glClearBufferfi(uint buffer, int drawBuffer, float depth, int stencil);

    // --- programs
    public const uint VERTEX_SHADER = 0x8B31, FRAGMENT_SHADER = 0x8B30, COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82, INFO_LOG_LENGTH = 0x8B84, PROGRAM_BINARY_LENGTH = 0x8741, PROGRAM_BINARY_RETRIEVABLE_HINT = 0x8257, INVALID_INDEX = 0xFFFFFFFF;
    [DllImport(Lib)] public static extern uint glCreateShader(uint type);
    [DllImport(Lib)] public static extern void glDeleteShader(uint shader);
    [DllImport(Lib)] public static extern void glShaderSource(uint shader, int count, byte** strings, int* lengths);
    [DllImport(Lib)] public static extern void glCompileShader(uint shader);
    [DllImport(Lib)] public static extern void glGetShaderiv(uint shader, uint name, int* value);
    [DllImport(Lib)] public static extern void glGetShaderInfoLog(uint shader, int size, int* length, byte* log);
    [DllImport(Lib)] public static extern uint glCreateProgram();
    [DllImport(Lib)] public static extern void glDeleteProgram(uint program);
    [DllImport(Lib)] public static extern void glAttachShader(uint program, uint shader);
    [DllImport(Lib)] public static extern void glDetachShader(uint program, uint shader);
    [DllImport(Lib)] public static extern void glLinkProgram(uint program);
    [DllImport(Lib)] public static extern void glGetProgramiv(uint program, uint name, int* value);
    [DllImport(Lib)] public static extern void glGetProgramInfoLog(uint program, int size, int* length, byte* log);
    [DllImport(Lib)] public static extern void glProgramParameteri(uint program, uint name, int value);
    [DllImport(Lib)] public static extern void glGetProgramBinary(uint program, int size, int* length, uint* format, void* binary);
    [DllImport(Lib)] public static extern void glProgramBinary(uint program, uint format, void* binary, int length);
    [DllImport(Lib)] public static extern void glUseProgram(uint program);
    [DllImport(Lib)] public static extern int glGetUniformLocation(uint program, byte* name);
    [DllImport(Lib)] public static extern void glUniform1i(int location, int value);
    [DllImport(Lib)] public static extern uint glGetUniformBlockIndex(uint program, byte* name);
    [DllImport(Lib)] public static extern void glUniformBlockBinding(uint program, uint block, uint binding);

    // --- drawing
    public const uint POINTS = 0, LINES = 1, LINE_STRIP = 3, TRIANGLES = 4, TRIANGLE_STRIP = 5;
    [DllImport(Lib)] public static extern void glDrawArrays(uint mode, int first, int count);
    [DllImport(Lib)] public static extern void glDrawArraysInstanced(uint mode, int first, int count, int instances);
    [DllImport(Lib)] public static extern void glDrawElements(uint mode, int count, uint type, void* offset);
    [DllImport(Lib)] public static extern void glDrawElementsInstanced(uint mode, int count, uint type, void* offset, int instances);
    [DllImport(Lib)] public static extern void glDrawElementsBaseVertex(uint mode, int count, uint type, void* offset, int baseVertex);
    [DllImport(Lib)] public static extern void glDrawElementsInstancedBaseVertex(uint mode, int count, uint type, void* offset, int instances, int baseVertex);

    // --- synchronisation
    public const uint SYNC_GPU_COMMANDS_COMPLETE = 0x9117, SYNC_FLUSH_COMMANDS_BIT = 1, ALREADY_SIGNALED = 0x911A, TIMEOUT_EXPIRED = 0x911B, CONDITION_SATISFIED = 0x911C, WAIT_FAILED = 0x911D;
    [DllImport(Lib)] public static extern nint glFenceSync(uint condition, uint flags);
    [DllImport(Lib)] public static extern uint glClientWaitSync(nint sync, uint flags, ulong timeout);
    [DllImport(Lib)] public static extern void glDeleteSync(nint sync);
    [DllImport(Lib)] public static extern void glFlush();
    [DllImport(Lib)] public static extern void glFinish();

    // --- timer queries (EXT_disjoint_timer_query shares these entry points with ES 3 queries)
    public const uint TIME_ELAPSED = 0x88BF, QUERY_RESULT = 0x8866, QUERY_RESULT_AVAILABLE = 0x8867, GPU_DISJOINT = 0x8FBB;
    [DllImport(Lib)] public static extern void glGenQueries(int n, uint* ids);
    [DllImport(Lib)] public static extern void glDeleteQueries(int n, uint* ids);
    [DllImport(Lib)] public static extern void glBeginQuery(uint target, uint id);
    [DllImport(Lib)] public static extern void glEndQuery(uint target);
    [DllImport(Lib)] public static extern void glGetQueryObjectuiv(uint id, uint name, uint* value);

    // --- debug output
    public const uint DEBUG_SOURCE_APPLICATION = 0x824A, DEBUG_TYPE_ERROR = 0x824C, DEBUG_TYPE_UNDEFINED_BEHAVIOR = 0x824E, DEBUG_TYPE_PERFORMANCE = 0x8250, DEBUG_SEVERITY_HIGH = 0x9146, DEBUG_SEVERITY_MEDIUM = 0x9147, DEBUG_SEVERITY_NOTIFICATION = 0x826B, DONT_CARE = 0x1100, PROGRAM = 0x82E2, TEXTURE = 0x1702, BUFFER = 0x82E0, FRAMEBUFFER_LABEL = 0x8D40;
    [DllImport(Lib)] public static extern void glDebugMessageCallback(delegate* unmanaged<uint, uint, uint, uint, int, byte*, void*, void> callback, void* user);
    [DllImport(Lib)] public static extern void glDebugMessageControl(uint source, uint type, uint severity, int count, uint* ids, byte enabled);
    [DllImport(Lib)] public static extern void glPushDebugGroup(uint source, uint id, int length, byte* message);
    [DllImport(Lib)] public static extern void glPopDebugGroup();
    [DllImport(Lib)] public static extern void glObjectLabel(uint kind, uint name, int length, byte* label);
#pragma warning restore format
}
