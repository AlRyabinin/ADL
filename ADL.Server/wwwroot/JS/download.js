window.adlDownload = {
    /**
     * Открывает системный диалог выбора файла.
     */
    openFilePicker: function (inputId) {
        const input = document.getElementById(inputId);

        if (!input) {
            throw new Error(
                `Поле выбора файла '${inputId}' не найдено.`
            );
        }

        input.click();
    },

    /**
     * Скачивает файл, переданный из Blazor Server.
     */
    downloadFromStream: async function (fileName, streamReference) {
        const arrayBuffer = await streamReference.arrayBuffer();

        const blob = new Blob(
            [arrayBuffer],
            { type: "application/json;charset=utf-8" }
        );

        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");

        link.href = url;
        link.download = fileName;
        link.style.display = "none";

        document.body.appendChild(link);
        link.click();
        link.remove();

        setTimeout(() => URL.revokeObjectURL(url), 1000);
    }
};