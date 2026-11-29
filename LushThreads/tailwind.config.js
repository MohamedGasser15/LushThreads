/** @type {import('tailwindcss').Config} */
module.exports = {
    content: [
        "./Areas/**/*.cshtml",
        "./Views/**/*.cshtml",
        "./wwwroot/js/**/*.js"
    ],
    safelist: [
        "text-[#088170]",
        "hover:text-[#088170]",
        "bg-[#088170]",
        "border-[#088170]",
        "focus:ring-[#088170]",
        "border-[#088178]",
        "bg-[#088178]",
        "text-[#088178]",
        "border-gray-300",
        "hidden",
        "opacity-0",
        "-translate-y-2",
        "translate-x-0",
        "translate-x-full"
    ],
    theme: {
        extend: {
            fontFamily: {
                sans: [
                    "Inter",
                    "system-ui",
                    "-apple-system",
                    "BlinkMacSystemFont",
                    "\"Segoe UI\"",
                    "Roboto",
                    "\"Helvetica Neue\"",
                    "Arial",
                    "\"Noto Sans\"",
                    "sans-serif",
                    "\"Apple Color Emoji\"",
                    "\"Segoe UI Emoji\"",
                    "\"Segoe UI Symbol\"",
                    "\"Noto Color Emoji\""
                ]
            },
            colors: {
                primary: "#088178"
            }
        }
    },
    plugins: []
};
