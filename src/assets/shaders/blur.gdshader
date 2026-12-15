shader_type canvas_item;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;
uniform float blur_radius : hint_range(0.0, 32.0) = 16.0;
uniform float lod_level : hint_range(0.0, 5.0) = 2.5;
uniform vec4 tint_color : source_color = vec4(0.04, 0.05, 0.08, 0.55);

// 24 направления по кругу в 3 кольцах для плавного размытия без квадратов
const vec2 OFFSETS[24] = vec2[](
	// Внутреннее кольцо (радиус ~0.35)
	vec2( 0.35,  0.00), vec2( 0.25,  0.25), vec2( 0.00,  0.35), vec2(-0.25,  0.25),
	vec2(-0.35,  0.00), vec2(-0.25, -0.25), vec2( 0.00, -0.35), vec2( 0.25, -0.25),
	// Среднее кольцо (радиус ~0.70)
	vec2( 0.70,  0.00), vec2( 0.61,  0.35), vec2( 0.35,  0.61), vec2( 0.00,  0.70),
	vec2(-0.35,  0.61), vec2(-0.61,  0.35), vec2(-0.70,  0.00), vec2(-0.61, -0.35),
	vec2(-0.35, -0.61), vec2( 0.00, -0.70), vec2( 0.35, -0.61), vec2( 0.61, -0.35),
	// Внешнее кольцо (радиус 1.00)
	vec2( 1.00,  0.00), vec2( 0.00,  1.00), vec2(-1.00,  0.00), vec2( 0.00, -1.00)
);

void fragment() {
	vec2 px = SCREEN_PIXEL_SIZE * blur_radius;
	vec3 acc = textureLod(screen_texture, SCREEN_UV, lod_level).rgb * 0.2;
	float weight_sum = 0.2;

	for (int i = 0; i < 24; i++) {
		float dist = length(OFFSETS[i]);
		// Плавный спад веса к краям круга, чтобы не было резких границ
		float w = smoothstep(1.15, 0.15, dist);
		vec2 uv = clamp(SCREEN_UV + OFFSETS[i] * px, vec2(0.001), vec2(0.999));
		acc += textureLod(screen_texture, uv, lod_level).rgb * w;
		weight_sum += w;
	}

	vec3 blurred = acc / weight_sum;
	vec3 final_rgb = mix(blurred, tint_color.rgb, tint_color.a);
	COLOR = vec4(final_rgb, 1.0);
}