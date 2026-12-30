window.adlButtonEditor = {
    capturePointer: (element, pointerId) => {
        if (element && typeof element.setPointerCapture === "function") {
            try {
                element.setPointerCapture(pointerId);
            } catch {
                // Pointer may have been released before capture; dragging remains usable inside the canvas.
            }
        }
    },

    getCanvasPoint: (element, clientX, clientY, logicalWidth, logicalHeight) => {
        if (!element) {
            return { x: 0, y: 0 };
        }

        const bounds = element.getBoundingClientRect();
        if (!bounds.width || !bounds.height) {
            return { x: 0, y: 0 };
        }

        return {
            x: (clientX - bounds.left) * logicalWidth / bounds.width,
            y: (clientY - bounds.top) * logicalHeight / bounds.height
        };
    }
};
