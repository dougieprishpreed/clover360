// Host check of xsdk's src/display.c (console/xsdk/patches/display_check.sh): the display registers as plain memory,
// a thread standing in for the hardware's acknowledgements (LUT autofill done, flips taken), and snapshots of every
// register after each call.
#include <pthread.h>
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include <gpu_private.h>
#include <xsdk/display.h>
#include <xsdk/kernel.h>

uint32_t regs[0x8000];
volatile uint32_t *gpu_registers = regs;
static VIDEO_MODE mode;
static volatile int running = 1;

void VdQueryVideoMode(VIDEO_MODE *m) { *m = mode; }
void xsdk_log_write(const char *format, ...)
{
	va_list ap;
	va_start(ap, format);
	printf("  log: ");
	vprintf(format, ap);
	printf("\n");
	va_end(ap);
}
// A real sleep: display.c gives the hardware 100 of these to answer, and the stand-in thread needs a turn on a busy PC.
NTSTATUS xsdk_thread_sleep(uint32_t ms) { usleep(ms * 1000); return 0; }
#ifdef KERNEL_SCALER
// xsdk-sd-interlaced-output.patch's kernel call, refused here: only 480i and 576i make it, which this doesn't check.
uint32_t VdInitializeScaler(uint32_t source_xy, uint32_t source_wh, uint32_t output_xy, uint32_t output_wh,
	uint32_t front_buffer_wh, uint32_t vertical_filter_type, const D3DFILTER_PARAMETERS *vertical_filter,
	uint32_t horizontal_filter_type, const D3DFILTER_PARAMETERS *horizontal_filter)
{
	(void)source_xy; (void)source_wh; (void)output_xy; (void)output_wh; (void)front_buffer_wh;
	(void)vertical_filter_type; (void)vertical_filter; (void)horizontal_filter_type; (void)horizontal_filter;
	return 0;
}
#endif

static void *hardware(void *arg)
{
	(void)arg;
	while (running) {
		((volatile uint32_t *)regs)[0x1928] |= 2;   // DC_LUT_AUTOFILL done
		((volatile uint32_t *)regs)[0x183B] = 0;    // D1CRTC_DOUBLE_BUFFER_CONTROL taken
		((volatile uint32_t *)regs)[0x194C] = 2000; // line counter past any height
	}
	return NULL;
}

static void snap(const char *what)
{
	// Every register but the ones the stand-in thread changes, as one hash, and the scaler block itself.
	uint64_t h = 1469598103934665603ull;
	for (uint32_t i = 0; i < 0x8000; i++) {
		if (i == 0x1928 || i == 0x183B || i == 0x194C)
			continue;
		h = (h ^ regs[i]) * 1099511628211ull;
		h = (h ^ i) * 1099511628211ull;
	}
	printf("  %-10s hash %016llx  en %u taps %X vp %08X q %X hf %X hs %08X hp %X vf %08X vs %08X vp %X bot %X\n", what,
		(unsigned long long)h, regs[0x1964], regs[0x1965], regs[0x1961], regs[0x197A], regs[0x196C], regs[0x196D],
		regs[0x196E], regs[0x1970], regs[0x1971], regs[0x1972], regs[0x1977]);
}

int main(int argc, char **argv)
{
	// output width height interlaced widescreen, then the kernel's vertical factor and bottom phase (hex)
	if (argc < 5)
		return 2;
	mode.display_width = atoi(argv[1]);
	mode.display_height = atoi(argv[2]);
	mode.is_interlaced = atoi(argv[3]);
	mode.is_widescreen = atoi(argv[4]);
	const uint32_t lines = argc > 5 ? strtoul(argv[5], NULL, 0) : mode.display_height;
	// The kernel's 640x480 scaling as docs/HARDWARE.md read it at 1080p, the vertical factor over `lines`.
	regs[0x1961] = 640u << 16 | 480;
	regs[0x1964] = 1;
	regs[0x1965] = 0x505;
	regs[0x197A] = 0x9F;
	regs[0x196C] = 0;
	regs[0x196D] = (uint32_t)(((uint64_t)640 << 24) / mode.display_width) & ~0xFu;
	regs[0x196E] = (7u << 15) + (regs[0x196D] >> 9);
	regs[0x1970] = 0x01000000;
	regs[0x1971] = (uint32_t)(((uint64_t)480 << 24) / lines) & ~0xFu;
	regs[0x1972] = (7u << 15) + (regs[0x1971] >> 9);
	regs[0x1977] = argc > 6 ? strtoul(argv[6], NULL, 0) : 0;
	regs[0x194A] = mode.is_interlaced;
	regs[0x1844] = 0x1F000000;
	regs[0x1848] = 640;
	regs[0x184D] = 640;
	regs[0x184E] = 480;
#ifdef NEW
	if (argc > 7)
		xsdk_display_interlace_variant(strtoul(argv[7], NULL, 0));
#endif
	pthread_t t;
	pthread_create(&t, NULL, hardware, NULL);
	snap("kernel");
	uint32_t w = 0, h = 0;
	NTSTATUS s = xsdk_display_open(XSDK_DISPLAY_720P, &w, &h);
	printf("  open 0x%08X %ux%u\n", (unsigned)s, w, h);
	snap("open");
	xsdk_display_show(0x1A000000, 1280);
	snap("show");
	DisplaySize xam;
	if (xsdk_display_plan(640, 480, 640, &xam)) {
		xsdk_display_flip_sized(0x1B000000, &xam);
		snap("xam");
	}
	xsdk_display_close();
	snap("close");
	running = 0;
	pthread_join(t, NULL);
	return 0;
}
