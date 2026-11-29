var MainImg = document.getElementById("MainImg");
var smallimg = document.getElementsByClassName("small-img");
if (MainImg && smallimg.length > 0) {
    Array.from(smallimg).forEach(function (img) {
        img.onclick = function () {
            MainImg.src = img.src;
        };
    });
}


