window.adlButtonEditor = {
    capturePointer: (element, pointerId) => {
        if (element && typeof element.setPointerCapture === "function") {
            try {
                element.setPointerCapture(pointerId);
                return true;
            } catch {
                // Pointer may have been released before capture; use the fallback coordinate path.
                return false;
            }
        }

        return false;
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
            y: (clientY - bounds.top) * logicalHeight / bounds.height,
            scaleX: logicalWidth / bounds.width,
            scaleY: logicalHeight / bounds.height
        };
    }
};
